using Sgt.BuildingBlocks;

namespace Sgt.Modules.GamingFloor.Domain;

public enum TerminalKind
{
    Tablet,
    TablePc,
}

/// <summary>
/// Casinoya ait kayıtlı cihaz (kararlar 9b: yalnız kayıtlı tablet/PC işlem yapar). Kod, istekteki X-Terminal değeridir.
/// IP tabanlı (IP:...) terminal adı kayıt edilemez; kişisel cihaz böylece işlem yapamaz.
/// </summary>
public sealed class CasinoTerminal
{
    private readonly List<FloorChange> _pending = [];

    private CasinoTerminal(Guid id, TenantId tenantId, string code, TerminalKind kind, DateTimeOffset registeredAt, string keyHash)
    {
        KeyHash = keyHash;
        Id = id;
        TenantId = tenantId;
        Code = code;
        Kind = kind;
        RegisteredAt = registeredAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Code { get; }

    public TerminalKind Kind { get; }

    public DateTimeOffset RegisteredAt { get; }

    /// <summary>Cihaz sırrının SHA-256 özeti; sırrın kendisi saklanmaz.</summary>
    public string KeyHash { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsActive => RevokedAt is null;

    public IReadOnlyList<FloorChange> PendingChanges => _pending;

    public static string Normalize(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    public static Result<CasinoTerminal> Register(Guid id, TenantId tenantId, string? code, TerminalKind kind, string keyHash, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var normalized = Normalize(code);
        if (normalized.Length is < 2 or > 100 || normalized.StartsWith("IP:", StringComparison.Ordinal)
            || !normalized.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
        {
            return FloorErrors.InvalidTerminalCode;
        }

        var terminal = new CasinoTerminal(id, tenantId, normalized, kind, at, keyHash);
        terminal.Record(FloorChangeKind.TerminalRegistered, $"{normalized} {kind}", audit, at);
        return terminal;
    }

    public static CasinoTerminal Restore(Guid id, TenantId tenantId, string code, TerminalKind kind, DateTimeOffset registeredAt, DateTimeOffset? revokedAt, string keyHash) =>
        new(id, tenantId, code, kind, registeredAt, keyHash) { RevokedAt = revokedAt };

    public bool AcceptsKey(string? presented) => IsActive && DeviceKey.Matches(KeyHash, presented);

    /// <summary>Sır döndürme: eski sır hemen geçersiz olur (kayıp/ele geçirilme).</summary>
    public Result RotateKey(string newKeyHash, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsActive)
        {
            return FloorErrors.TerminalAlreadyRevoked;
        }

        KeyHash = newKeyHash;
        Record(FloorChangeKind.TerminalKeyRotated, Code, audit, at);
        return Result.Success();
    }

    public Result Revoke(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsActive)
        {
            return FloorErrors.TerminalAlreadyRevoked;
        }

        RevokedAt = at;
        Record(FloorChangeKind.TerminalRevoked, Code, audit, at);
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();

    private void Record(FloorChangeKind kind, string detail, AuditContext audit, DateTimeOffset at) =>
        _pending.Add(new FloorChange(Guid.NewGuid(), kind, detail, audit, at));
}
