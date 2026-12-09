using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.Hotel.Contracts;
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

/// <summary>
/// Kapalı F&amp;B adisyon ödemesinin onaylı ters kaydı (Spec 053 KK2): orijinal anahtarla AYNI tutarda negatif gerçek (taraflar çevrilir). Yeni anahtar tanımlamaz.
/// Kaynak kimliği talep kimliğidir (tek seferlik). Bu sürümde yalnız comp düzeltilir; diğer türler (nakit, oda hesabı) kendi akışlarından ters kayıt alır.
/// </summary>
public sealed class FbPaymentCorrectedPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<FbPaymentCorrectedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } = [];

    protected override Guid SourceId(FbPaymentCorrectedV1 e) => e.CorrectionId;

    protected override IReadOnlyList<SourceFact> Facts(FbPaymentCorrectedV1 e) =>
        e.Method == "Comp" ? One("fb.comp_redeemed", e.Currency, -e.Amount, $"F&B comp ödemesi düzeltildi {e.TabId}") : None;
}

/// <summary>
/// Otelin reddettiği F&amp;B oda hesabı kaydı (Spec 053 KK1): orijinal <c>fb.room_charge</c> alacağı AYNI birim/tutarla negatif gerçekle kapanır.
/// Yeni anahtar tanımlamaz (Keys boş); eşleme <c>fb.room_charge</c>'tan gelir. Kaynak kimliği ödeme kimliğinden türetilir ki orijinal kayıtla çakışmasın;
/// aynı ret iki kez gelse tek kayıt oluşur.
/// </summary>
public sealed class FbRoomChargeRejectedPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<FbRoomChargeRejectedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } = [];

    protected override Guid SourceId(FbRoomChargeRejectedV1 e) => new(System.Security.Cryptography.SHA256.HashData(e.PaymentId.ToByteArray().Concat("room-charge-rejected"u8.ToArray()).ToArray())[..16]);

    protected override IReadOnlyList<SourceFact> Facts(FbRoomChargeRejectedV1 e) => One("fb.room_charge", e.Currency, -e.Amount, $"F&B oda hesabı reddedildi {e.TabId}");
}

/// <summary>
/// Otel (S Vista) folio hareketleri (HotelFolioChangedV1) → gelir, depozito, tahsilat gerçekleri (Folio para biriminde, brüt tutar; vergi oranı eşlemede
/// yapılandırılır, brüt − net = vergi). Eşleme tohumu yoktur: her anahtar için eşleme tanımlanana kadar gerçekler askıya düşer (kaybolmaz).
/// Tekrar kararı folio kaleminin kimliğine dayanır (farklı olay kimlikli çift teslimat çift kayıt üretmez).
/// <para>
/// ÇİFTE KAYIT KORUMASI: F&amp;B satışından gelen (SourceId dolu) folio kalemi gelir olarak YAZILMAZ; iptalinde fb.room_charge negatif yazılıp alacak kapanır.
/// ELLE girilen F&amp;B kalemi (SourceId yok) F&amp;B tarafında satış olayı üretmediği için hotel.charge.food_beverage ile tanınır; iki yol birbirini dışlar. F&amp;B satışı geliri F&amp;B tarafında
/// (<see cref="FbRoomChargePostingConsumer"/>: fb.room_charge) bir kez tanınır; oda hesabına yazılan F&amp;B kalemi folio'da yalnız misafir alacağıdır.
/// Bu nedenle fb.room_charge eşlemesinin borç hesabı, otel tahsilat/gelir eşlemelerinin misafir folio alacağı hesabıyla AYNI olmalıdır.
/// </para>
/// Ters kayıt (ChargeReversed/PaymentReversed) aynı anahtarla negatif gerçektir (taraflar çevrilir). Depozito iadesi (IsDeposit) depozito anahtarıyla ters yazılır
/// (depozito yükümlülüğü kapanır, folio alacağı etkilenmez). Comp ödemesi de ödeme anahtarıdır (hotel.payment.comp).
/// </summary>
public sealed class HotelFolioPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<HotelFolioChangedV1>(poster, inbox, unitOfWork)
{
    private static readonly Dictionary<string, string> ChargeKeys = new(StringComparer.Ordinal)
    {
        ["RoomCharge"] = "hotel.charge.room",
        ["Spa"] = "hotel.charge.spa",
        ["MeetingRoom"] = "hotel.charge.meeting_room",
        ["Laundry"] = "hotel.charge.laundry",
        ["Other"] = "hotel.charge.other",
        ["FoodBeverage"] = "hotel.charge.food_beverage", // yalnız elle girilen kalem (SourceId yok); satıştan gelen kalem Facts'te ayrıca ele alınır
    };

    private static readonly Dictionary<string, string> PaymentKeys = new(StringComparer.Ordinal)
    {
        ["Cash"] = "hotel.payment.cash",
        ["Card"] = "hotel.payment.card",
        ["BankTransfer"] = "hotel.payment.bank_transfer",
        ["Comp"] = "hotel.payment.comp",
    };

    private static readonly Dictionary<string, string> DepositKeys = new(StringComparer.Ordinal)
    {
        ["Cash"] = "hotel.deposit.cash",
        ["Card"] = "hotel.deposit.card",
        ["BankTransfer"] = "hotel.deposit.bank_transfer",
    };

    public override IReadOnlyList<SourceKeyInfo> Keys { get; } =
    [
        new("hotel.charge.room", "Otel oda ücreti (gelir; vergi oranı eşlemede yapılandırılır; misafir folio alacağı)"),
        new("hotel.charge.spa", "Otel SPA geliri (vergi oranı eşlemede)"),
        new("hotel.charge.meeting_room", "Otel toplantı salonu geliri (vergi oranı eşlemede)"),
        new("hotel.charge.laundry", "Otel çamaşırhane geliri (vergi oranı eşlemede)"),
        new("hotel.charge.other", "Otel diğer folio geliri (vergi oranı eşlemede)"),
        new("hotel.charge.food_beverage", "Folio'ya ELLE girilen F&B kalemi geliri (F&B satış olayı olmayan; satıştan gelen kalem fb.room_charge ile tanınır)"),
        new("hotel.payment.cash", "Folio nakit tahsilatı (kasa; misafir folio alacağı kapanır)"),
        new("hotel.payment.card", "Folio kart tahsilatı (POS/banka; misafir folio alacağı kapanır)"),
        new("hotel.payment.bank_transfer", "Folio havale tahsilatı (banka; misafir folio alacağı kapanır)"),
        new("hotel.payment.comp", "Folio'ya casino comp ile ödeme (comp gideri; misafir folio alacağı kapanır)"),
        new("hotel.deposit.cash", "Folio nakit depozitosu (kasa; alınan depozito yükümlülüğü)"),
        new("hotel.deposit.card", "Folio kart depozitosu (POS/banka; alınan depozito yükümlülüğü)"),
        new("hotel.deposit.bank_transfer", "Folio havale depozitosu (banka; alınan depozito yükümlülüğü)"),
    ];

    protected override Guid SourceId(HotelFolioChangedV1 e) => e.EntryId ?? e.EventId;

    protected override IReadOnlyList<SourceFact> Facts(HotelFolioChangedV1 e)
    {
        var kind = e.EntryKind ?? string.Empty;
        var isCharge = e.Change is "ChargePosted" or "ChargeReversed";
        var key = e.Change switch
        {
            "ChargePosted" or "ChargeReversed" => ChargeKeys.GetValueOrDefault(kind),
            "DepositTaken" => DepositKeys.GetValueOrDefault(kind),
            "PaymentReversed" when e.IsDeposit => DepositKeys.GetValueOrDefault(kind), // depozito iadesi: depozito yükümlülüğü kapanır, folio alacağı değişmez
            "PaymentTaken" or "PaymentReversed" => PaymentKeys.GetValueOrDefault(kind),
            _ => null,
        };
        if (isCharge && kind == "FoodBeverage" && e.SourceId is not null)
        {
            // F&B satışından gelen kalem: gelir fb.room_charge'da tanındı. Kalem eklenirken ikinci kayıt yok; iptalinde fb.room_charge alacağı kapanır.
            key = e.Change == "ChargeReversed" ? "fb.room_charge" : null;
        }

        if (key is null || e.EntryId is null)
        {
            return None; // folio açma/kapama/düzeltme talebi değer üretmez
        }

        var sign = e.Change.EndsWith("Reversed", StringComparison.Ordinal) ? -1m : 1m;
        if (key == "fb.room_charge" && e.SourceCurrency is not null)
        {
            // fb.room_charge orijinal F&B satışının birim/tutarıyla tanındı; ters kayıt AYNI birim/tutarda olmalı (folio kuru çevirmiş olabilir).
            return One(key, e.SourceCurrency, sign * e.SourceAmount, $"Otel folio {e.FolioId} {e.Change} {kind}");
        }

        return One(key, e.Currency, sign * e.Amount, $"Otel folio {e.FolioId} {e.Change} {kind}");
    }
}

/// <summary>
/// Otel cari hesap (city ledger) tahsilatı (Spec 062): şirket havale/kartla öder (Settled) → banka borç, alıcılar (120) alacak. Folio bakiyesinin cariye aktarımı
/// (Transferred) yevmiye üretmez: misafir ve şirket alacağı standart planda aynı 120 Alıcılar hesabındadır (alt hesap ayrımı otel cari defterindedir).
/// </summary>
public sealed class HotelCityLedgerPostingConsumer(IAutoPoster poster, IAccountingInbox inbox, IAccountingUnitOfWork unitOfWork) : PostingConsumer<HotelCityLedgerChangedV1>(poster, inbox, unitOfWork)
{
    public override IReadOnlyList<SourceKeyInfo> Keys { get; } =
    [
        new("hotel.city_ledger.settlement", "Otel cari hesap tahsilatı (banka/POS; şirketten alacak kapanır)"),
    ];

    protected override Guid SourceId(HotelCityLedgerChangedV1 e) => e.EntryId ?? e.EventId;

    protected override IReadOnlyList<SourceFact> Facts(HotelCityLedgerChangedV1 e) =>
        e.Change == "Settled" ? One("hotel.city_ledger.settlement", e.Currency, e.Amount, $"Otel cari tahsilat {e.AccountId} {e.Method}") : None;
}

/// <summary>Kayıtlı tüm <see cref="IPostingSource"/>'lardan kaynak anahtarı kataloğu.</summary>
public sealed class SourceKeyCatalog(IEnumerable<IPostingSource> sources) : ISourceKeyCatalog
{
    public IReadOnlyList<SourceKeyInfo> All { get; } = sources.SelectMany(s => s.Keys).OrderBy(k => k.Key, StringComparer.Ordinal).ToList();

    public bool Contains(string key) => All.Any(k => k.Key == key);
}
