using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

public enum ServiceKind
{
    Spa,
    MeetingRoom,
}

/// <summary>SPA / toplantı salonu (Spec 043 KK4). Saatlik fiyat KDV dahil (brüt).</summary>
public sealed class ServiceResource
{
    private readonly List<HotelChange> _pending = [];

    private ServiceResource(Guid id, TenantId tenantId, string code, string name, ServiceKind kind, Money hourlyRate, decimal taxRatePercent)
    {
        Id = id;
        TenantId = tenantId;
        Code = code;
        Name = name;
        Kind = kind;
        HourlyRate = hourlyRate;
        TaxRatePercent = taxRatePercent;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Code { get; }

    public string Name { get; }

    public ServiceKind Kind { get; }

    public Money HourlyRate { get; }

    public decimal TaxRatePercent { get; }

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static Result<ServiceResource> Define(
        Guid id, TenantId tenantId, string? code, string? name, string? kind, string? currency, decimal hourlyRate, decimal taxRatePercent, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var c = HotelRules.Code(code, 20);
        if (c.IsFailure)
        {
            return c.Error;
        }

        var n = HotelRules.Name(name);
        if (n.IsFailure)
        {
            return n.Error;
        }

        if (!Enum.TryParse<ServiceKind>(kind, true, out var k) || !Enum.IsDefined(k))
        {
            return HotelErrors.ResourceInvalid;
        }

        var cur = HotelRules.Currency(currency);
        if (cur.IsFailure)
        {
            return cur.Error;
        }

        if (!HotelRules.IsAmount(hourlyRate))
        {
            return HotelErrors.InvalidAmount;
        }

        if (!HotelRules.IsTaxRate(taxRatePercent))
        {
            return HotelErrors.InvalidTaxRate;
        }

        var resource = new ServiceResource(id, tenantId, c.Value, n.Value, k, Money.Of(hourlyRate, cur.Value), taxRatePercent);
        resource._pending.Add(HotelChange.Of("ServiceResourceDefined", $"{resource.Code} {k}", audit, at));
        return resource;
    }

    public static ServiceResource Restore(Guid id, TenantId tenantId, string code, string name, ServiceKind kind, Money hourlyRate, decimal taxRatePercent) =>
        new(id, tenantId, code, name, kind, hourlyRate, taxRatePercent);

    public void ClearPendingChanges() => _pending.Clear();
}

public enum BookingStatus
{
    Booked,
    Completed,
    Cancelled,
    NoShow,
}

/// <summary>Hizmet rezervasyonu (Spec 043 KK5-6). Fiyat = saatlik fiyat × süre, anlık görüntü.</summary>
public sealed class ServiceBooking
{
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(12);

    private readonly List<HotelChange> _pending = [];

    private ServiceBooking(
        Guid id, TenantId tenantId, Guid resourceId, ServiceKind kind, DateTimeOffset start, DateTimeOffset end, Guid? reservationId, Money price, decimal taxRatePercent, BookingStatus status)
    {
        Id = id;
        TenantId = tenantId;
        ResourceId = resourceId;
        Kind = kind;
        Start = start;
        End = end;
        ReservationId = reservationId;
        Price = price;
        TaxRatePercent = taxRatePercent;
        Status = status;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid ResourceId { get; }

    public ServiceKind Kind { get; }

    public DateTimeOffset Start { get; }

    public DateTimeOffset End { get; }

    public Guid? ReservationId { get; }

    public Money Price { get; }

    public decimal TaxRatePercent { get; }

    public BookingStatus Status { get; private set; }

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    /// <summary>Saniye hassasiyeti: saklama ve idempotent tekrar karşılaştırması aynı değeri görür.</summary>
    public static DateTimeOffset Normalize(DateTimeOffset value) => value.AddTicks(-(value.Ticks % TimeSpan.TicksPerSecond));

    public static Result<ServiceBooking> Book(Guid id, ServiceResource resource, DateTimeOffset start, DateTimeOffset end, Guid? reservationId, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(audit);
        start = Normalize(start);
        end = Normalize(end);
        if (end <= start || end - start > MaxDuration || start < now)
        {
            return HotelErrors.BookingInvalid;
        }

        var price = decimal.Round(resource.HourlyRate.Amount * (decimal)(end - start).TotalMinutes / 60m, 2, MidpointRounding.AwayFromZero);
        if (price <= 0)
        {
            return HotelErrors.BookingInvalid;
        }

        var booking = new ServiceBooking(id, resource.TenantId, resource.Id, resource.Kind, start, end, reservationId, Money.Of(price, resource.HourlyRate.Currency), resource.TaxRatePercent, BookingStatus.Booked);
        booking._pending.Add(HotelChange.Of("BookingCreated", $"{resource.Code} {start:O}", audit, now));
        return booking;
    }

    public static ServiceBooking Restore(
        Guid id, TenantId tenantId, Guid resourceId, ServiceKind kind, DateTimeOffset start, DateTimeOffset end, Guid? reservationId, Money price, decimal taxRatePercent, BookingStatus status) =>
        new(id, tenantId, resourceId, kind, start, end, reservationId, price, taxRatePercent, status);

    public Result Complete(AuditContext audit, DateTimeOffset at) => Move(BookingStatus.Completed, "BookingCompleted", audit, at, at >= Start);

    /// <summary>Başlangıçtan önce iptal edilir.</summary>
    public Result Cancel(AuditContext audit, DateTimeOffset at) => Move(BookingStatus.Cancelled, "BookingCancelled", audit, at, at < Start);

    /// <summary>Başlangıç geçtikten sonra gelmeme.</summary>
    public Result MarkNoShow(AuditContext audit, DateTimeOffset at) => Move(BookingStatus.NoShow, "BookingNoShow", audit, at, at >= Start);

    private Result Move(BookingStatus to, string kind, AuditContext audit, DateTimeOffset at, bool timingOk)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != BookingStatus.Booked || !timingOk)
        {
            return HotelErrors.BookingStatus;
        }

        Status = to;
        _pending.Add(HotelChange.Of(kind, string.Empty, audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();
}
