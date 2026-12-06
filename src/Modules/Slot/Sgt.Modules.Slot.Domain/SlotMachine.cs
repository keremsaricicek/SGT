using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

/// <summary>
/// S Slot makine envanteri kaydı ve sayaç doğrulaması. Son okumayı tutar; yeni okuma ona göre doğrulanır, fark hesaplanır.
/// Okumaların tamamı ayrı, değiştirilemez kayıtlardır.
/// </summary>
public sealed class SlotMachine
{
    private SlotMachine(
        Guid id, TenantId tenantId, string assetNumber, string location, string brand, string model, decimal denomination, string currency,
        decimal theoreticalHoldPercent)
    {
        Id = id;
        TenantId = tenantId;
        AssetNumber = assetNumber;
        Location = location;
        Brand = brand;
        Model = model;
        Denomination = denomination;
        Currency = currency;
        TheoreticalHoldPercent = theoreticalHoldPercent;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string AssetNumber { get; }

    public string Location { get; }

    public string Brand { get; }

    public string Model { get; }

    public decimal Denomination { get; }

    public string Currency { get; }

    /// <summary>Makinenin teorik hold yüzdesi (giren paranın kasada kalması beklenen oranı), 0-100.</summary>
    public decimal TheoreticalHoldPercent { get; }

    /// <summary>Eşzamanlılık sürümü (PostgreSQL xmin). Makine her değiştiğinde artar; yeni makinede 0.</summary>
    public uint Version { get; private init; }

    public DateTimeOffset? LastReadAt { get; private set; }

    public SlotMeters? LastMeters { get; private set; }

    public static Result<SlotMachine> Define(
        Guid id, TenantId tenantId, string assetNumber, string location, string brand, string model, decimal denomination, string currency,
        decimal theoreticalHoldPercent)
    {
        var asset = (assetNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (asset.Length is < 1 or > 30 || !asset.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            return SlotErrors.InvalidAssetNumber;
        }

        if ((location ?? string.Empty).Trim().Length > SlotErrors.MaxMachineFieldLength || (brand ?? string.Empty).Trim().Length > SlotErrors.MaxMachineFieldLength
            || (model ?? string.Empty).Trim().Length > SlotErrors.MaxMachineFieldLength)
        {
            return SlotErrors.MachineFieldTooLong;
        }

        if (denomination <= 0)
        {
            return SlotErrors.InvalidDenomination;
        }

        if (theoreticalHoldPercent is < 0 or > 100 || decimal.Round(theoreticalHoldPercent, 2) != theoreticalHoldPercent)
        {
            return SlotErrors.InvalidTheoreticalHold;
        }

        if (!SupportedCurrencies.IsSupported(currency))
        {
            return SlotErrors.UnsupportedCurrency;
        }

        return new SlotMachine(
            id, tenantId, asset, Clean(location), Clean(brand), Clean(model), denomination, currency.Trim().ToUpperInvariant(), theoreticalHoldPercent);
    }

    public static SlotMachine Restore(
        Guid id, TenantId tenantId, string assetNumber, string location, string brand, string model, decimal denomination, string currency,
        decimal theoreticalHoldPercent, DateTimeOffset? lastReadAt, SlotMeters? lastMeters, uint version = 0) =>
        new(id, tenantId, assetNumber, location, brand, model, denomination, currency, theoreticalHoldPercent)
        {
            LastReadAt = lastReadAt,
            LastMeters = lastMeters,
            Version = version,
        };

    /// <summary>
    /// Okumayı doğrular ve makinenin son durumunu ilerletir. Sayaç geri giderse <see cref="SlotErrors.MeterWentBackwards"/> döner
    /// (uyarı üretmek çağıranın işidir); geriye sayım düzeltmesi okuma değil, ayrı bir düzeltme kaydıdır.
    /// </summary>
    public Result<RecordedReading> Record(MeterReading reading, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (!reading.Meters.IsValid)
        {
            return SlotErrors.InvalidMeters;
        }

        if (string.IsNullOrWhiteSpace(reading.Reference))
        {
            return SlotErrors.ReferenceRequired;
        }

        if (reading.Reference.Trim().Length > SlotErrors.MaxReferenceLength)
        {
            return SlotErrors.ReferenceTooLong;
        }

        if (reading.Note is { Length: > SlotErrors.MaxNoteLength })
        {
            return SlotErrors.NoteTooLong;
        }

        var window = MeterReadingWindow.Check(reading.ReadAt, now);
        if (window.IsFailure)
        {
            return window.Error;
        }

        if (LastReadAt is { } last && reading.ReadAt <= last)
        {
            return SlotErrors.ReadingNotAfterPrevious;
        }

        if (reading.IsReset && string.IsNullOrWhiteSpace(reading.Note))
        {
            return SlotErrors.ResetNoteRequired;
        }

        var previous = reading.IsReset ? SlotMeters.Zero : LastMeters ?? SlotMeters.Zero;
        if (reading.Meters.AnyBelow(previous))
        {
            return SlotErrors.MeterWentBackwards;
        }

        LastReadAt = reading.ReadAt;
        LastMeters = reading.Meters;
        return new RecordedReading(Id, reading, reading.Meters.Minus(previous));
    }

    /// <summary>
    /// Onaylanmış supervisor düzeltmesi: son okuma durumunu verilen değerlere çeker (ör. yanlışlıkla ileri tarihli okumanın
    /// yarattığı kilidi açmak için). Okuma kayıtları değişmez; yalnızca sonraki okumaların karşılaştırma tabanı değişir.
    /// </summary>
    public Result ApplyCorrectedState(DateTimeOffset lastReadAt, SlotMeters meters, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(meters);
        if (!meters.IsValid || MeterReadingWindow.Check(lastReadAt, now).IsFailure)
        {
            return SlotErrors.InvalidCorrectionState;
        }

        LastReadAt = lastReadAt;
        LastMeters = meters;
        return Result.Success();
    }

    private static string Clean(string? value) => (value ?? string.Empty).Trim();
}
