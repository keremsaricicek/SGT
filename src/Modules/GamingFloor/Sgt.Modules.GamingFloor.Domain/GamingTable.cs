using Sgt.BuildingBlocks;

namespace Sgt.Modules.GamingFloor.Domain;

/// <summary>Bir masa oturumu (açılış–kapanış).</summary>
public sealed record TableSession(
    Guid Id, DateTimeOffset OpenedAt, UserId OpenedBy, DateTimeOffset? ClosedAt, UserId? ClosedBy, decimal OpeningStock = 0m, decimal? ClosingStock = null)
{
    public bool IsOpen => ClosedAt is null;
}

/// <summary>Canlı oyun masası ve oturumları (Spec 007 KK1–KK2).</summary>
public sealed class GamingTable
{
    private readonly List<TableSession> _sessions = [];
    private readonly List<FloorChange> _pending = [];

    private GamingTable(
        Guid id, TenantId tenantId, string code, GameType gameType, string currency, decimal minBet, decimal maxBet, decimal houseEdgePercent, int handsPerHour,
        bool isActive = true)
    {
        IsActive = isActive;
        Id = id;
        TenantId = tenantId;
        Code = code;
        GameType = gameType;
        Currency = currency;
        MinBet = minBet;
        MaxBet = maxBet;
        HouseEdgePercent = houseEdgePercent;
        HandsPerHour = handsPerHour;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Code { get; }

    public GameType GameType { get; private set; }

    public string Currency { get; }

    public decimal MinBet { get; private set; }

    public decimal MaxBet { get; private set; }

    /// <summary>Kasa avantajı yüzde olarak (ör. 2.5).</summary>
    public decimal HouseEdgePercent { get; private set; }

    public int HandsPerHour { get; private set; }

    /// <summary>Pasif masa açılamaz ve rating başlatılamaz; kod ve para birimi sabittir (Finance defteri masa koduyla tutulur).</summary>
    public bool IsActive { get; private set; }

    public IReadOnlyList<TableSession> Sessions => _sessions;

    public bool IsOpen => _sessions.Any(s => s.IsOpen);

    public TableSession? OpenSession => _sessions.SingleOrDefault(s => s.IsOpen);

    public IReadOnlyList<FloorChange> PendingChanges => _pending;

    public static Result<GamingTable> Define(
        Guid id, TenantId tenantId, string code, GameType gameType, string currency, decimal minBet, decimal maxBet,
        decimal houseEdgePercent, int handsPerHour, AuditContext audit, DateTimeOffset at)
    {
        var normalizedCode = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (normalizedCode.Length is < 2 or > 20 || !normalizedCode.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            return FloorErrors.InvalidTableCode;
        }

        if (!SupportedCurrencies.IsSupported(currency))
        {
            return FloorErrors.UnsupportedCurrency;
        }

        var values = ValidateValues(minBet, maxBet, houseEdgePercent, handsPerHour);
        if (values.IsFailure)
        {
            return values.Error;
        }

        var table = new GamingTable(id, tenantId, normalizedCode, gameType, currency.Trim().ToUpperInvariant(), minBet, maxBet, houseEdgePercent, handsPerHour);
        table.Record(FloorChangeKind.TableDefined, normalizedCode, audit, at);
        return table;
    }

    private static Result ValidateValues(decimal minBet, decimal maxBet, decimal houseEdgePercent, int handsPerHour)
    {
        if (minBet <= 0 || minBet > maxBet || decimal.Round(minBet, 2) != minBet || decimal.Round(maxBet, 2) != maxBet)
        {
            return FloorErrors.InvalidLimits;
        }

        if (houseEdgePercent is < 0 or > 100)
        {
            return FloorErrors.InvalidHouseEdge;
        }

        return handsPerHour is < 1 or > 1000 ? FloorErrors.InvalidHandsPerHour : Result.Success();
    }

    /// <summary>Tanım düzenleme (Spec 058): kod ve para birimi sabittir. Limit değişimi süren rating'leri etkilemez (yeni bahisler yeni limite göre doğrulanır).</summary>
    public Result Update(GameType gameType, decimal minBet, decimal maxBet, decimal houseEdgePercent, int handsPerHour, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var values = ValidateValues(minBet, maxBet, houseEdgePercent, handsPerHour);
        if (values.IsFailure)
        {
            return values;
        }

        GameType = gameType;
        MinBet = minBet;
        MaxBet = maxBet;
        HouseEdgePercent = houseEdgePercent;
        HandsPerHour = handsPerHour;
        Record(FloorChangeKind.TableUpdated, $"{Code} {gameType} {minBet}-{maxBet} {Currency}", audit, at);
        return Result.Success();
    }

    /// <summary>Açık masa pasife alınamaz. Zaten pasifse etkisizdir (idempotent).</summary>
    public Result Deactivate(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (IsOpen)
        {
            return FloorErrors.TableOpenCannotDeactivate;
        }

        if (IsActive)
        {
            IsActive = false;
            Record(FloorChangeKind.TableDeactivated, Code, audit, at);
        }

        return Result.Success();
    }

    public Result Activate(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsActive)
        {
            IsActive = true;
            Record(FloorChangeKind.TableActivated, Code, audit, at);
        }

        return Result.Success();
    }

    public static GamingTable Restore(
        Guid id, TenantId tenantId, string code, GameType gameType, string currency, decimal minBet, decimal maxBet, decimal houseEdgePercent,
        int handsPerHour, IEnumerable<TableSession> sessions, bool isActive = true)
    {
        var table = new GamingTable(id, tenantId, code, gameType, currency, minBet, maxBet, houseEdgePercent, handsPerHour, isActive);
        table._sessions.AddRange(sessions);
        return table;
    }

    /// <summary>Açılış stoğu masa para biriminde ≥ 0, 2 haneli (Spec 028 KK1); otoritatif stok Finance'tedir.</summary>
    public Result Open(AuditContext audit, DateTimeOffset at, decimal openingStock = 0m)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (openingStock < 0 || decimal.Round(openingStock, 2) != openingStock)
        {
            return FloorErrors.InvalidOpeningStock;
        }

        if (!IsActive)
        {
            return FloorErrors.TableInactive;
        }

        if (IsOpen)
        {
            return FloorErrors.TableAlreadyOpen;
        }

        _sessions.Add(new TableSession(Guid.NewGuid(), at, audit.Actor, null, null, openingStock));
        Record(FloorChangeKind.TableOpened, openingStock > 0 ? $"{Code} açılış stoğu {openingStock} {Currency}" : Code, audit, at);
        return Result.Success();
    }

    /// <summary>Masada süren rating varsa kapanmaz (KK2); bu sayı rating deposundan gelir.</summary>
    /// <summary>
    /// Kapanış envanteri (Spec 057): masadaki sayılmış chip/plak toplamı, masa para biriminde ≥ 0, 2 haneli; boşsa sayılmamış demektir ve masa win hesaplanmaz.
    /// </summary>
    public Result Close(int runningRatings, AuditContext audit, DateTimeOffset at, decimal? closingStock = null)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (closingStock is { } stock && (stock < 0 || decimal.Round(stock, 2) != stock))
        {
            return FloorErrors.InvalidClosingStock;
        }

        var open = _sessions.SingleOrDefault(s => s.IsOpen);
        if (open is null)
        {
            return FloorErrors.TableNotOpen;
        }

        if (runningRatings > 0)
        {
            return FloorErrors.RatingsStillRunning;
        }

        _sessions[_sessions.IndexOf(open)] = open with { ClosedAt = at, ClosedBy = audit.Actor, ClosingStock = closingStock };
        Record(FloorChangeKind.TableClosed, closingStock is { } c ? $"{Code} kapanış envanteri {c} {Currency}" : Code, audit, at);
        return Result.Success();
    }

    public bool AcceptsBet(decimal averageBet) =>
        averageBet >= MinBet && averageBet <= MaxBet && decimal.Round(averageBet, 2) == averageBet;

    public void ClearPendingChanges() => _pending.Clear();

    private void Record(FloorChangeKind kind, string detail, AuditContext audit, DateTimeOffset at) =>
        _pending.Add(new FloorChange(Guid.NewGuid(), kind, detail, audit, at));
}
