using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Ports;

/// <summary>Karar tablolarının ortak imleçli liste isteği (yeniden eskiye; zaman + kimlik; filtre SQL'de; Take+1 satır döner).</summary>
public sealed record DecisionPageRequest(DecisionStatus? Status, EmployeeId? EmployeeId, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public interface IPayrollRatesRepository
{
    Task<PayrollRates?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Yürürlükteki oranlar: onaylı en yeni öneri; yoksa null.</summary>
    Task<PayrollRates?> Active(TenantId tenantId, CancellationToken ct);

    Task<bool> HasPending(TenantId tenantId, CancellationToken ct);

    void Add(PayrollRates rates);

    void SaveDecision(PayrollRates rates);

    Task<IReadOnlyList<PayrollRates>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct);
}

public interface IAdvanceRepository
{
    Task<Advance?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(Advance advance);

    /// <summary>
    /// Personel başına kilit (transaction sonuna kadar; pg_advisory_xact_lock): eşzamanlı avans talep/onayları tavan kontrolünde sıraya girer.
    /// Kilit, sonraki Commit ile bırakılır; Commit çağrılmazsa bağlam atılınca geri alınır.
    /// </summary>
    Task LockEmployee(TenantId tenantId, EmployeeId employeeId, CancellationToken ct);

    /// <summary>
    /// Bekleyen + onaylı avansların (except hariç, yalnız verilen para biriminde) geri alınmamış toplamı: tutar − ÖDENMİŞ bordrolarda kesilen taksitler.
    /// Bekleyen/onaylı-ödenmemiş/reddedilen bordro taksiti bakiyeyi azaltmaz.
    /// </summary>
    Task<decimal> Outstanding(TenantId tenantId, EmployeeId employeeId, string currency, Guid? except, CancellationToken ct);

    void SaveDecision(Advance advance);

    Task<IReadOnlyList<Advance>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct);
}

public interface IDeductionRepository
{
    Task<Deduction?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(Deduction deduction);

    void SaveDecision(Deduction deduction);

    Task<IReadOnlyList<Deduction>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct);
}

public interface ITroncRepository
{
    Task<TroncPool?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(TroncPool pool);

    void SaveDecision(TroncPool pool);

    Task<IReadOnlyList<TroncPool>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct);
}

public sealed record PayrollRunPageRequest(DecisionStatus? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed record PayrollRunSummary(
    Guid Id, int Year, int Month, string Status, Guid RatesId, Guid RequestedBy, DateTimeOffset RequestedAt, Guid? DecidedBy, DateTimeOffset? PaidAt, IReadOnlyList<PayrollTotalDto> Totals);

public interface IPayrollRunRepository
{
    /// <summary>Koşuyu satırları, bağlantıları ve oranlarıyla getirir.</summary>
    Task<PayrollRun?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(PayrollRun run);

    /// <summary>Karar veya ödeme durumunu yazar (bağlantılar ret'te veritabanı tarafından serbest bırakılır).</summary>
    void Save(PayrollRun run);

    /// <summary>Dönem için bekleyen veya onaylı koşu var mı.</summary>
    Task<bool> ActiveExists(TenantId tenantId, int year, int month, CancellationToken ct);

    /// <summary>Satır yüklemez; toplamlar SQL'de gruplanır. Yeniden eskiye, imleçli; Take+1 satır döner.</summary>
    Task<IReadOnlyList<PayrollRunSummary>> List(TenantId tenantId, PayrollRunPageRequest page, CancellationToken ct);

    /// <summary>Satır sırasına (1 tabanlı) göre artan; filtre SQL'de.</summary>
    Task<IReadOnlyList<(int LineNo, PayrollLine Line)>> Lines(TenantId tenantId, Guid runId, long? afterLineNo, int take, CancellationToken ct);
}

/// <summary>Bordro girdilerini veritabanında süzerek toplar (bellekte tüm tabloyu çekmez): dönemde çalışan personel, bağlanmamış onaylı kalemler.</summary>
public interface IPayrollInputReader
{
    Task<PayrollInputs> Read(TenantId tenantId, PayrollRates rates, int year, int month, CancellationToken ct);
}

/// <summary>İptal edilebilirlik için kalemin anlık durumu: tutar, tahsil edilen, açık (bekleyen/onaylı-ödenmemiş) koşuya bağlı mı, başka iptal talebi var mı.</summary>
public sealed record CancellableItem(EmployeeId EmployeeId, string Currency, decimal Amount, DecisionStatus Status, decimal Recovered, bool InOpenRun, bool OtherCancellationExists);

public interface IPayrollCancellationRepository
{
    Task<PayrollItemCancellation?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Kalemi ve iptal edilebilirlik bilgisini okur; exceptCancellationId'li talep "başka iptal" sayılmaz. Kalem yoksa null.</summary>
    Task<CancellableItem?> FindItem(TenantId tenantId, PayrollItemKind kind, Guid itemId, Guid? exceptCancellationId, CancellationToken ct);

    void Add(PayrollItemCancellation cancellation);

    void SaveDecision(PayrollItemCancellation cancellation);

    Task<IReadOnlyList<PayrollItemCancellation>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct);
}
