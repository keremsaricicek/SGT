using Sgt.BuildingBlocks;

namespace Sgt.Modules.FoodBeverage.Domain;

public enum TabStatus
{
    Open,
    Closed,
}

public enum PaymentMethod
{
    Cash,
    Comp,
    RoomCharge,
}

/// <summary>
/// Adisyon kalemi (append-only). Ad/fiyat/oran ekleme anındaki anlık görüntüdür. Ters kalem negatif adetlidir ve orijinale bağlıdır.
/// Fiyat KDV dahil (brüt) tutardır.
/// </summary>
public sealed record TabLine(
    Guid Id, Guid MenuItemId, string Name, int Quantity, Money UnitPrice, decimal TaxRatePercent, Guid? ReversesLineId, AuditContext Audit, DateTimeOffset At)
{
    public UserId AddedBy => Audit.Actor;

    public decimal Total => Quantity * UnitPrice.Amount;

    public decimal TaxAmount => Pricing.TaxOf(Total, TaxRatePercent);

    public bool IsReversal => ReversesLineId is not null;
}

/// <summary>Kapatma isteğindeki ödeme. Id istemci idempotency anahtarıdır.</summary>
public sealed record PaymentInput(Guid Id, PaymentMethod Method, decimal Amount, Guid? PlayerId, string? RoomReference);

/// <summary>Kapanıştaki ödeme (append-only).</summary>
public sealed record TabPayment(Guid Id, PaymentMethod Method, Money Amount, Guid? PlayerId, string? RoomReference);

/// <summary>Kalem iptal isteği (dört göz). Onayda orijinale bağlı ters kalem eklenir.</summary>
public sealed class VoidRequest
{
    private VoidRequest(Guid id, Guid lineId, string note, FourEyesDecision decision, DateTimeOffset requestedAt, AuditContext requestAudit, AuditContext? decisionAudit)
    {
        Id = id;
        LineId = lineId;
        Note = note;
        Decision = decision;
        RequestedAt = requestedAt;
        RequestAudit = requestAudit;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public Guid LineId { get; }

    /// <summary>Serbest metin: kişisel/sağlık verisi yazılmaz.</summary>
    public string Note { get; }

    public FourEyesDecision Decision { get; }

    public DateTimeOffset RequestedAt { get; }

    /// <summary>İstek anındaki Actor, Terminal, ReasonCode, CorrelationId.</summary>
    public AuditContext RequestAudit { get; }

    /// <summary>Karar anındaki denetim bilgisi; karar yoksa null.</summary>
    public AuditContext? DecisionAudit { get; private set; }

    public static VoidRequest Create(Guid id, Guid lineId, string note, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        return new(id, lineId, note, FourEyesDecision.Request(audit.Actor), at, audit, null);
    }

    public static VoidRequest Restore(Guid id, Guid lineId, string note, FourEyesDecision decision, DateTimeOffset requestedAt, AuditContext requestAudit, AuditContext? decisionAudit) =>
        new(id, lineId, note, decision, requestedAt, requestAudit, decisionAudit);

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var decided = Decision.Decide(audit.Actor, approve, at);
        if (decided.IsSuccess)
        {
            DecisionAudit = audit;
        }

        return decided;
    }
}

/// <summary>
/// Adisyon (Spec 031, 033). Kalemler ve ödemeler append-only'dir; kalem düzeltmesi yalnızca orijinale bağlı, tek seferlik, dört gözlü ters kalemle yapılır.
/// </summary>
public sealed class Tab
{
    /// <summary>Oda/folio referansı: harf-rakamla başlar; harf, rakam, boşluk, nokta, eğik çizgi, tire; en çok 20 karakter (DB CHECK ile aynı).</summary>
    public const string RoomReferencePattern = "^[A-Za-z0-9][A-Za-z0-9 ./-]{0,19}$";

    private static readonly System.Text.RegularExpressions.Regex RoomReferenceFormat =
        new(RoomReferencePattern, System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private readonly List<TabLine> _lines = [];
    private readonly List<VoidRequest> _voids = [];
    private readonly List<TabPayment> _payments = [];
    private readonly List<FbChange> _pending = [];

    private Tab(Guid id, TenantId tenantId, Guid outletId, string place, string currency, Guid? playerId, UserId openedBy, DateTimeOffset openedAt, TabStatus status)
    {
        Id = id;
        TenantId = tenantId;
        OutletId = outletId;
        Place = place;
        Currency = currency;
        PlayerId = playerId;
        OpenedBy = openedBy;
        OpenedAt = openedAt;
        Status = status;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid OutletId { get; }

    /// <summary>Masa veya makine etiketi (ör. "Masa 4", "Slot 12-03").</summary>
    public string Place { get; private set; }

    public string Currency { get; }

    public Guid? PlayerId { get; }

    public UserId OpenedBy { get; }

    public DateTimeOffset OpenedAt { get; }

    public TabStatus Status { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public UserId? ClosedBy { get; private set; }

    public IReadOnlyList<TabLine> Lines => _lines;

    public IReadOnlyList<VoidRequest> VoidRequests => _voids;

    public IReadOnlyList<TabPayment> Payments => _payments;

    public IReadOnlyList<FbChange> PendingChanges => _pending;

    public bool IsOpen => Status == TabStatus.Open;

    /// <summary>Ters kalemler düşülmüş toplam (brüt).</summary>
    public decimal Total => _lines.Sum(l => l.Total);

    public decimal TaxTotal => _lines.Sum(l => l.TaxAmount);

    public static Result<Tab> Open(
        Guid id, TenantId tenantId, Guid outletId, string place, string currency, Guid? playerId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var cleanPlace = (place ?? string.Empty).Trim();
        if (cleanPlace.Length is 0 or > 50)
        {
            return FbErrors.PlaceRequired;
        }

        var cur = (currency ?? string.Empty).Trim().ToUpperInvariant();
        if (!SupportedCurrencies.IsSupported(cur))
        {
            return FbErrors.UnsupportedCurrency;
        }

        var tab = new Tab(id, tenantId, outletId, cleanPlace, cur, playerId, audit.Actor, at, TabStatus.Open);
        tab._pending.Add(new FbChange(Guid.NewGuid(), "Opened", $"{cleanPlace} {cur}", audit, at));
        return tab;
    }

    public static Tab Restore(
        Guid id, TenantId tenantId, Guid outletId, string place, string currency, Guid? playerId, UserId openedBy, DateTimeOffset openedAt,
        TabStatus status, DateTimeOffset? closedAt, UserId? closedBy, IEnumerable<TabLine> lines, IEnumerable<VoidRequest> voids, IEnumerable<TabPayment> payments)
    {
        var tab = new Tab(id, tenantId, outletId, place, currency, playerId, openedBy, openedAt, status)
        {
            ClosedAt = closedAt,
            ClosedBy = closedBy,
        };
        tab._lines.AddRange(lines);
        tab._voids.AddRange(voids);
        tab._payments.AddRange(payments);
        return tab;
    }

    public TabLine? FindLine(Guid lineId) => _lines.Find(l => l.Id == lineId);

    public VoidRequest? FindVoid(Guid requestId) => _voids.Find(v => v.Id == requestId);

    public Result<TabLine> AddLine(Guid lineId, MenuItem item, int quantity, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return FbErrors.TabClosed;
        }

        if (quantity is < 1 or > 999)
        {
            return FbErrors.InvalidQuantity;
        }

        if (!item.IsActive)
        {
            return FbErrors.ItemInactive;
        }

        if (item.Price.Currency != Currency)
        {
            return FbErrors.CurrencyMismatch;
        }

        var line = new TabLine(lineId, item.Id, item.Name, quantity, item.Price, item.TaxRatePercent, null, audit, at);
        _lines.Add(line);
        _pending.Add(new FbChange(Guid.NewGuid(), "LineAdded", $"{line.Id} {quantity} x {item.Name} {line.Total} {Currency}", audit, at));
        return line;
    }

    public Result RequestVoid(Guid requestId, Guid lineId, string note, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return FbErrors.TabClosed;
        }

        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 500)
        {
            return FbErrors.NoteRequired;
        }

        var line = FindLine(lineId);
        if (line is null)
        {
            return FbErrors.LineNotFound;
        }

        if (line.IsReversal || _lines.Exists(l => l.ReversesLineId == lineId) || _voids.Exists(v => v.LineId == lineId && v.Decision.IsPending))
        {
            return FbErrors.LineNotVoidable;
        }

        _voids.Add(VoidRequest.Create(requestId, lineId, note.Trim(), audit, at));
        _pending.Add(new FbChange(Guid.NewGuid(), "VoidRequested", $"{requestId} kalem {lineId}", audit, at));
        return Result.Success();
    }

    /// <summary>Başka bir kullanıcı karar verir. Onayda orijinale bağlı negatif ters kalem eklenir.</summary>
    public Result DecideVoid(Guid requestId, bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var request = FindVoid(requestId);
        if (request is null)
        {
            return FbErrors.VoidRequestNotFound;
        }

        if (!IsOpen)
        {
            return FbErrors.TabClosed;
        }

        var decided = request.Decide(approve, audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        if (approve)
        {
            var original = FindLine(request.LineId)!;
            _lines.Add(original with { Id = Guid.NewGuid(), Quantity = -original.Quantity, ReversesLineId = original.Id, Audit = audit, At = at });
        }

        _pending.Add(new FbChange(Guid.NewGuid(), approve ? "VoidApproved" : "VoidRejected", $"{requestId} kalem {request.LineId}", audit, at));
        return Result.Success();
    }

    public Result AssignPlace(string place, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return FbErrors.TabClosed;
        }

        var clean = (place ?? string.Empty).Trim();
        if (clean.Length is 0 or > 50)
        {
            return FbErrors.PlaceRequired;
        }

        _pending.Add(new FbChange(Guid.NewGuid(), "PlaceAssigned", $"{Place} -> {clean}", audit, at));
        Place = clean;
        return Result.Success();
    }

    /// <summary>Ödemelerin toplamı adisyon toplamına tam eşit olmalıdır; aynı ödemelerle tekrar kapatma etkisizdir (handler yeniden kontrol eder).</summary>
    public Result Close(IReadOnlyList<PaymentInput> payments, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(payments);
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return FbErrors.TabClosed;
        }

        if (_voids.Exists(v => v.Decision.IsPending))
        {
            return FbErrors.VoidPending;
        }

        var built = new List<TabPayment>();
        foreach (var p in payments)
        {
            var valid = Validate(p, built);
            if (valid.IsFailure)
            {
                return valid.Error;
            }

            built.Add(valid.Value);
        }

        if (built.Sum(p => p.Amount.Amount) != Total)
        {
            return FbErrors.PaymentMismatch;
        }

        _payments.AddRange(built);
        Status = TabStatus.Closed;
        ClosedAt = at;
        ClosedBy = audit.Actor;
        _pending.Add(new FbChange(Guid.NewGuid(), "Closed", $"toplam {Total} {Currency}, vergi {TaxTotal}", audit, at));
        return Result.Success();
    }

    /// <summary>Kapalı adisyonun ödemeleri verilenlerle aynı mı (idempotent tekrar için).</summary>
    public bool HasSamePayments(IReadOnlyList<PaymentInput> payments) =>
        payments.Count == _payments.Count
        && payments.All(p => _payments.Exists(x =>
            x.Id == p.Id && x.Method == p.Method && x.Amount.Amount == p.Amount && x.PlayerId == p.PlayerId
            && string.Equals(x.RoomReference, p.RoomReference?.Trim(), StringComparison.Ordinal)));

    public void ClearPendingChanges() => _pending.Clear();

    private Result<TabPayment> Validate(PaymentInput p, List<TabPayment> built)
    {
        if (!Enum.IsDefined(p.Method) || p.Amount <= 0 || decimal.Round(p.Amount, 2) != p.Amount || built.Exists(x => x.Id == p.Id))
        {
            return FbErrors.InvalidPayment;
        }

        var room = p.RoomReference?.Trim();
        var valid = p.Method switch
        {
            PaymentMethod.Comp => p.PlayerId is not null && room is null,
            PaymentMethod.RoomCharge => room is not null && RoomReferenceFormat.IsMatch(room) && p.PlayerId is null,
            _ => p.PlayerId is null && room is null,
        };

        return valid ? new TabPayment(p.Id, p.Method, Money.Of(p.Amount, Currency), p.PlayerId, room) : FbErrors.InvalidPayment;
    }
}
