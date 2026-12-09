using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

public enum AlertKind
{
    /// <summary>Sayaç önceki okumadan küçük geldi ve sıfırlama işaretlenmedi (anormal düşüş).</summary>
    MeterDecrease,

    /// <summary>Slot kumbara sayımı ile sayaç drop farkı eşiği aştı.</summary>
    DropVariance,
}

/// <summary>Operatörün görmesi gereken uyarı. Üretildikten sonra yalnızca "görüldü" olarak işaretlenir.</summary>
public sealed class MeterAlert
{
    private MeterAlert(Guid id, TenantId tenantId, Guid machineId, AlertKind kind, string detail, DateTimeOffset raisedAt)
    {
        Id = id;
        TenantId = tenantId;
        MachineId = machineId;
        Kind = kind;
        Detail = detail;
        RaisedAt = raisedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid MachineId { get; }

    public AlertKind Kind { get; }

    public string Detail { get; }

    public DateTimeOffset RaisedAt { get; }

    public DateTimeOffset? AcknowledgedAt { get; private set; }

    public UserId? AcknowledgedBy { get; private set; }

    public bool IsOpen => AcknowledgedAt is null;

    /// <summary>Reddedilen okuma için uyarı üretir; ayrıntı hangi sayaçların ne kadar düştüğünü söyler.</summary>
    public static MeterAlert MeterDecreased(TenantId tenantId, Guid machineId, string assetNumber, SlotMeters previous, SlotMeters attempted, DateTimeOffset readAt, DateTimeOffset raisedAt)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(attempted);
        var dropped = new List<string>();
        AddIfBelow(dropped, "coin_in", attempted.CoinIn, previous.CoinIn);
        AddIfBelow(dropped, "coin_out", attempted.CoinOut, previous.CoinOut);
        AddIfBelow(dropped, "jackpot", attempted.Jackpot, previous.Jackpot);
        AddIfBelow(dropped, "drop", attempted.Drop, previous.Drop);
        AddIfBelow(dropped, "games_played", attempted.GamesPlayed, previous.GamesPlayed);
        var detail = $"{assetNumber} {readAt:u}: sayaç düştü ({string.Join(", ", dropped)}).";
        return new MeterAlert(Guid.NewGuid(), tenantId, machineId, AlertKind.MeterDecrease, detail, raisedAt);
    }

    public static MeterAlert DropVarianceExceeded(TenantId tenantId, Guid machineId, string assetNumber, decimal variance, decimal threshold, DateTimeOffset raisedAt) =>
        new(Guid.NewGuid(), tenantId, machineId, AlertKind.DropVariance,
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{assetNumber}: sayım farkı {variance} eşik {threshold} değerini aştı."), raisedAt);

    public static MeterAlert Restore(
        Guid id, TenantId tenantId, Guid machineId, AlertKind kind, string detail, DateTimeOffset raisedAt, DateTimeOffset? acknowledgedAt, UserId? acknowledgedBy) =>
        new(id, tenantId, machineId, kind, detail, raisedAt) { AcknowledgedAt = acknowledgedAt, AcknowledgedBy = acknowledgedBy };

    public Result Acknowledge(UserId by, DateTimeOffset at)
    {
        if (!IsOpen)
        {
            return Result.Success();
        }

        AcknowledgedAt = at;
        AcknowledgedBy = by;
        return Result.Success();
    }

    private static void AddIfBelow(List<string> list, string name, decimal attempted, decimal previous)
    {
        if (attempted < previous)
        {
            list.Add(FormattableString.Invariant($"{name} {previous} → {attempted}"));
        }
    }
}
