using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

/// <summary>Personel kaydı (Spec 037). Durum yalnızca davranış metoduyla değişir; para/ücret sözleşmededir.</summary>
public sealed class Employee
{
    private Employee(
        EmployeeId id, TenantId tenantId, EmployeeNumber number, EmployeeDetails details, DateOnly hireDate, EmployeeStatus status,
        DateOnly? terminationDate, Guid? linkedPlayerId, AuditContext createdAudit, DateTimeOffset createdAt, DateTimeOffset? anonymizedAt = null, DateTimeOffset? terminatedRecordedAt = null)
    {
        AnonymizedAt = anonymizedAt;
        TerminatedRecordedAt = terminatedRecordedAt;
        Id = id;
        TenantId = tenantId;
        Number = number;
        Details = details;
        HireDate = hireDate;
        Status = status;
        TerminationDate = terminationDate;
        LinkedPlayerId = linkedPlayerId;
        CreatedAudit = createdAudit;
        CreatedAt = createdAt;
    }

    public EmployeeId Id { get; }

    public TenantId TenantId { get; }

    public EmployeeNumber Number { get; }

    public EmployeeDetails Details { get; private set; }

    public DateOnly HireDate { get; }

    public EmployeeStatus Status { get; private set; }

    public DateOnly? TerminationDate { get; private set; }

    /// <summary>Personel aynı zamanda oyuncuysa CasinoPlayer oyuncu kimliği (Spec 040 oyun yasağı eşlemesi).</summary>
    public Guid? LinkedPlayerId { get; private set; }

    public AuditContext CreatedAudit { get; }

    public DateTimeOffset CreatedAt { get; }

    /// <summary>Anonimleştirme anı (Spec 054); dolu ise kişisel alanlar geri döndürülemez biçimde değişmiştir. Bordro kalemleri personel kimliğiyle kalır.</summary>
    public DateTimeOffset? AnonymizedAt { get; private set; }

    public bool IsAnonymized => AnonymizedAt is not null;

    /// <summary>İşten çıkışın SUNUCUDA kaydedildiği an (kullanıcı tarihi değil). Saklama süresi için güvenilir taban.</summary>
    public DateTimeOffset? TerminatedRecordedAt { get; private set; }

    /// <summary>Saklama süresinin başladığı gün: girilen iş sonu tarihi ile kayıt günün büyüğü (geçmişe tarihli çıkışla süre kısaltılamaz).</summary>
    public DateOnly? RetentionStart =>
        TerminationDate is { } t ? (TerminatedRecordedAt is { } r && DateOnly.FromDateTime(r.UtcDateTime) > t ? DateOnly.FromDateTime(r.UtcDateTime) : t) : null;

    /// <summary>İşten çıkış tarihi bugünden en fazla bu kadar gün geriye yazılabilir.</summary>
    public const int MaxBackdateDays = 366;

    /// <summary>Anonim kayıtta doğum tarihi yerine yazılan sabit değer (sütun boş bırakılamaz).</summary>
    public static readonly DateOnly AnonymousBirthDate = new(1900, 1, 1);

    public bool IsActive => Status == EmployeeStatus.Active;

    public static Result<Employee> Hire(
        EmployeeId id, TenantId tenantId, EmployeeNumber number, EmployeeDetails normalized, DateOnly hireDate, DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(normalized);
        ArgumentNullException.ThrowIfNull(audit);
        if (hireDate.Year < 1990 || hireDate > today.AddYears(1) || hireDate < normalized.BirthDate.AddYears(EmployeeDetails.MinimumAge))
        {
            return HrErrors.InvalidDate;
        }

        return new Employee(id, tenantId, number, normalized, hireDate, EmployeeStatus.Active, null, null, audit, at);
    }

    public static Employee Restore(
        EmployeeId id, TenantId tenantId, EmployeeNumber number, EmployeeDetails details, DateOnly hireDate, EmployeeStatus status,
        DateOnly? terminationDate, Guid? linkedPlayerId, AuditContext createdAudit, DateTimeOffset createdAt, DateTimeOffset? anonymizedAt = null, DateTimeOffset? terminatedRecordedAt = null) =>
        new(id, tenantId, number, details, hireDate, status, terminationDate, linkedPlayerId, createdAudit, createdAt, anonymizedAt, terminatedRecordedAt);

    public Result EnsureActive() => IsActive ? Result.Success() : HrErrors.EmployeeTerminated;

    public Result UpdateDetails(EmployeeDetails normalized)
    {
        ArgumentNullException.ThrowIfNull(normalized);
        var active = EnsureActive();
        if (active.IsFailure)
        {
            return active;
        }

        Details = normalized;
        return Result.Success();
    }

    public Result Terminate(DateOnly date, DateOnly today, DateTimeOffset recordedAt)
    {
        if (!IsActive)
        {
            return HrErrors.AlreadyTerminated;
        }

        if (date < HireDate || date > today || date < today.AddDays(-MaxBackdateDays))
        {
            return HrErrors.InvalidDate;
        }

        Status = EmployeeStatus.Terminated;
        TerminationDate = date;
        TerminatedRecordedAt = recordedAt;
        return Result.Success();
    }

    /// <summary>Personeli oyuncu kaydıyla eşler (veya <c>null</c> ile çözer); oyun yasağı bu eşleşmeyle işler.</summary>
    public void LinkPlayer(Guid? playerId) => LinkedPlayerId = playerId;

    /// <summary>
    /// Kişisel alanları <c>ANON-&lt;kısa kimlik&gt;</c> ile değiştirir (Spec 054 KK2). Yalnız işten çıkmış personel için ve yasal asgari saklama süresi
    /// (iş sonu tarihinden itibaren <paramref name="retentionYears"/> yıl) dolduktan sonra yapılır. Kimlik, numara, bordro ve sözleşme kayıtları kalır. Tekrar çağrı etkisizdir.
    /// </summary>
    public Result Anonymize(int retentionYears, DateOnly today, DateTimeOffset at)
    {
        if (IsAnonymized)
        {
            return Result.Success();
        }

        if (IsActive || RetentionStart is not { } terminated)
        {
            return HrErrors.AnonymizationNotAllowed;
        }

        if (retentionYears < 0 || terminated.AddYears(retentionYears) > today)
        {
            return HrErrors.RetentionNotElapsed;
        }

        Details = new EmployeeDetails("ANON", $"ANON-{Id.Value:N}"[..13], AnonymousBirthDate, Details.Nationality, Details.DocumentType, $"ANON-{Id.Value:N}", null);
        AnonymizedAt = at;
        return Result.Success();
    }
}
