using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Modules.Accounting.Application.Posting;

/// <summary>
/// Kaynak olay → muhasebe gerçeği tüketicisi tabanı. Inbox ile idempotent; yevmiye ve inbox kaydı aynı transaction'da yazılır.
/// Yeni olay kaynağı = yeni türetilmiş sınıf (K1); eşleme tablosu ve yevmiye mantığı değişmez.
/// </summary>
public abstract class PostingConsumer<TEvent>(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : IIntegrationEventHandler<TEvent>, IPostingSource
    where TEvent : IAuditableEvent
{
    public abstract IReadOnlyList<SourceKeyInfo> Keys { get; }

    public async Task Handle(TEvent integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var handler = GetType().Name;
        if (await inbox.AlreadyProcessed(integrationEvent.EventId, handler, ct))
        {
            return;
        }

        var facts = Facts(integrationEvent);
        if (facts.Count > 0)
        {
            await poster.Post(new PostingBatch(integrationEvent.TenantId, SourceId(integrationEvent), integrationEvent.OccurredAt, integrationEvent.Audit, facts), ct);
        }

        inbox.MarkProcessed(integrationEvent.EventId, handler);
        await unitOfWork.Commit(ct);
    }

    protected abstract IReadOnlyList<SourceFact> Facts(TEvent e);

    /// <summary>Kaynak kimliği (tekrar kararı anahtarı): varsayılan olay kimliği; kaynağın kendi kalıcı kimliği (ör. ödeme) varsa onu verin ki farklı olay kimlikli çift teslimat çift kayıt üretmesin.</summary>
    protected virtual Guid SourceId(TEvent e) => e.EventId;

    protected static IReadOnlyList<SourceFact> None { get; } = [];

    protected static IReadOnlyList<SourceFact> One(string key, string currency, decimal amount, string description) =>
        amount == 0 ? None : [new SourceFact(key, currency, amount, description)];
}

/// <summary>Oyuncu hesabı: onaylanan işlemler. Plaka değişimi ve marker kopyaları değer/kayıt üretmez (marker ayrı olaydan gelir).</summary>
public sealed class PlayerAccountPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<PlayerAccountChangedV1>(poster, inbox, unitOfWork)
{
    private static readonly string[] SkippedKinds = ["PlaqueExchange", "MarkerIssue", "MarkerRepayment"];

    public override IReadOnlyList<SourceKeyInfo> Keys { get; } =
    [
        new("player_account.BuyIn", "Oyuncu hesabına nakit/chip alımı (tutar pozitif)"),
        new("player_account.HandResult", "El sonucu (kazanç pozitif, kayıp negatif; negatifte taraflar çevrilir)"),
        new("player_account.CashOut", "Oyuncuya nakit ödeme"),
        new("player_account.Discount", "Kayıp iskontosu"),
        new("player_account.CryptoPurchase", "Kripto ile chip alımı"),
        new("player_account.ChipAdjustment", "Chip getirme/çekme düzeltmesi (işaretli)"),
    ];

    protected override IReadOnlyList<SourceFact> Facts(PlayerAccountChangedV1 e) =>
        e.Change != "Approved" || SkippedKinds.Contains(e.Kind)
            ? None
            : One($"player_account.{e.Kind}", e.Currency, e.Amount, $"Oyuncu hesabı {e.Kind} {e.TransactionId}");
}

public sealed class MarkerPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<MarkerChangedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } =
    [
        new("marker.Approved", "Marker verildi (anapara)"),
        new("marker.Repaid", "Marker geri ödemesi"),
    ];

    protected override IReadOnlyList<SourceFact> Facts(MarkerChangedV1 e) => e.Change switch
    {
        "Approved" => One("marker.Approved", e.Currency, e.Amount, $"Marker {e.MarkerId} verildi"),
        "Repaid" when e.RepaymentAmount is { } paid => One("marker.Repaid", e.Currency, paid, $"Marker {e.MarkerId} geri ödeme"),
        _ => None,
    };
}

public sealed class CashCompPaidPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<CashCompPayoutChangedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } = [new("cash_comp.Paid", "Nakit comp ödemesi kasadan yapıldı")];

    protected override IReadOnlyList<SourceFact> Facts(CashCompPayoutChangedV1 e) =>
        e.Change == "Paid" ? One("cash_comp.Paid", e.Currency, e.Amount, $"Nakit comp {e.CompId} ödendi") : None;
}

public sealed class CashCompGrantedPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<CashCompGrantedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } = [new("cash_comp.Granted", "Nakit değerli comp verildi (gider ve yükümlülük)")];

    protected override IReadOnlyList<SourceFact> Facts(CashCompGrantedV1 e) =>
        One("cash_comp.Granted", e.Currency, e.Amount, $"Nakit comp {e.CompId} verildi ({e.Kind})");
}

/// <summary>Ana kasa dış giriş/çıkışı: yalnız onaylanan işlemler; para birimi başına toplam. Çekmece devri ve sayım kasa içi harekettir.</summary>
public sealed class VaultPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<VaultOperationChangedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } =
    [
        new("vault.ExternalIn", "Ana kasaya dış giriş"),
        new("vault.ExternalOut", "Ana kasadan dış çıkış"),
    ];

    protected override IReadOnlyList<SourceFact> Facts(VaultOperationChangedV1 e)
    {
        if (e.Change != "Approved" || e.Kind is not ("ExternalIn" or "ExternalOut"))
        {
            return None;
        }

        return e.Lines.GroupBy(l => l.Currency).OrderBy(g => g.Key)
            .Select(g => new SourceFact($"vault.{e.Kind}", g.Key, g.Sum(l => Math.Abs(l.Amount)), $"Ana kasa {e.Kind} {e.OperationId}"))
            .Where(f => f.Amount != 0)
            .ToList();
    }
}

public sealed class FbCashPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<FbCashReceivedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } = [new("fb.cash_received", "F&B adisyonunda nakit tahsilat (vergi oranı eşlemede yapılandırılır)")];

    /// <summary>Tekrar kararı ödeme kimliğine dayanır (Finance de PaymentId ile savunur): aynı ödeme için farklı EventId'li ikinci olay yeni kayıt üretmez.</summary>
    protected override Guid SourceId(FbCashReceivedV1 e) => e.PaymentId;

    protected override IReadOnlyList<SourceFact> Facts(FbCashReceivedV1 e) => One("fb.cash_received", e.Currency, e.Amount, $"F&B nakit tahsilat {e.TabId}");
}

public sealed class FbCompPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<FbCompRedeemedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } = [new("fb.comp_redeemed", "F&B adisyonu oyuncu comp'u ile kapatıldı")];

    protected override IReadOnlyList<SourceFact> Facts(FbCompRedeemedV1 e) => One("fb.comp_redeemed", e.Currency, e.Amount, $"F&B comp ödemesi {e.TabId}");
}

public sealed class FbRoomChargePostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<FbRoomChargeRequestedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } = [new("fb.room_charge", "F&B adisyonu oda hesabına yazıldı (otel alacağı)")];

    protected override IReadOnlyList<SourceFact> Facts(FbRoomChargeRequestedV1 e) => One("fb.room_charge", e.Currency, e.Amount, $"F&B oda hesabı {e.TabId}");
}

/// <summary>
/// Ödenen bordro (PayrollPaidV1): para birimi başına gerçekler (maaş gideri, işveren SGK, kesintiler, avans mahsubu, bahşiş, ödenen net). Eşleme tohumu yoktur:
/// her anahtar için eşleme tanımlanana kadar gerçekler askıya düşer (kaybolmaz). Tekrar kararı koşu kimliğine dayanır.
/// </summary>
public sealed class PayrollPaidPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<PayrollPaidV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } =
    [
        new("payroll.salary_expense", "Bordro maaş gideri (brüt + mesai) ve ödenecek maaş"),
        new("payroll.employer_social", "Bordro işveren SGK gideri ve ödenecek SGK"),
        new("payroll.withholdings", "Bordro gelir vergisi + işçi SGK kesintisi (ödenecek maaştan ödenecek vergi/SGK'ya)"),
        new("payroll.tronc_paid", "Bahşiş payının bordroyla ödenmesi (ödenecek bahşişten ödenecek maaşa)"),
        new("payroll.advance_recovery", "Bordroda avans taksiti mahsubu (personel avans alacağı kapanır)"),
        new("payroll.other_deduction", "Bordroda diğer kesintiler"),
        new("payroll.net_paid", "Bordro net ödemesi (ödenecek maaş kapanır; kasa/banka çıkar)"),
    ];

    protected override Guid SourceId(PayrollPaidV1 e) => e.RunId;

    protected override IReadOnlyList<SourceFact> Facts(PayrollPaidV1 e)
    {
        var facts = new List<SourceFact>();
        foreach (var t in (e.Totals ?? []).OrderBy(t => t.Currency, StringComparer.Ordinal))
        {
            var label = $"Bordro {e.Year}-{e.Month:00}";
            void Add(string key, decimal amount)
            {
                if (amount != 0)
                {
                    facts.Add(new SourceFact(key, t.Currency, amount, $"{label} {key}"));
                }
            }

            Add("payroll.salary_expense", t.Gross + t.OvertimePay);
            Add("payroll.employer_social", t.EmployerSocial);
            Add("payroll.withholdings", t.IncomeTax + t.EmployeeSocial);
            Add("payroll.tronc_paid", t.TroncPay);
            Add("payroll.advance_recovery", t.AdvanceDeduction);
            Add("payroll.other_deduction", t.OtherDeduction);
            Add("payroll.net_paid", t.Net);
        }

        return facts;
    }
}

/// <summary>Onaylı personel avansı: personel avans alacağı doğar (kasa/banka çıkışı). Tekrar kararı avans kimliğine dayanır.</summary>
public sealed class StaffAdvancePostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<StaffAdvanceApprovedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } = [new("staff_advance.approved", "Personel avansı verildi (personel avans alacağı; kasa/banka)")];

    protected override Guid SourceId(StaffAdvanceApprovedV1 e) => e.AdvanceId;

    protected override IReadOnlyList<SourceFact> Facts(StaffAdvanceApprovedV1 e) => One("staff_advance.approved", e.Currency, e.Amount, $"Personel avansı {e.AdvanceId}");
}

/// <summary>Dağıtılan bahşiş (tronc): bahşiş havuzundan ödenecek bahşişe (personel yükümlülüğü). Tekrar kararı havuz kimliğine dayanır.</summary>
public sealed class TroncPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<TroncDistributedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } = [new("tronc.distributed", "Bahşiş dağıtımı (bahşiş havuzu → ödenecek bahşiş)")];

    protected override Guid SourceId(TroncDistributedV1 e) => e.PoolId;

    protected override IReadOnlyList<SourceFact> Facts(TroncDistributedV1 e) => One("tronc.distributed", e.Currency, e.Total, $"Bahşiş dağıtımı {e.PoolId}");
}

/// <summary>Kayıtlı tüm <see cref="IPostingSource"/>'lardan kaynak anahtarı kataloğu.</summary>
public sealed class SourceKeyCatalog(IEnumerable<IPostingSource> sources) : ISourceKeyCatalog
{
    public IReadOnlyList<SourceKeyInfo> All { get; } = sources.SelectMany(s => s.Keys).OrderBy(k => k.Key, StringComparer.Ordinal).ToList();

    public bool Contains(string key) => All.Any(k => k.Key == key);
}
