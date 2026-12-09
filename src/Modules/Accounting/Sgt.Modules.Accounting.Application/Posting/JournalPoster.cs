using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Contracts;
using Sgt.Modules.Accounting.Domain;
using Sgt.Modules.Configuration.Contracts;

namespace Sgt.Modules.Accounting.Application.Posting;

public sealed record PostingRequest(
    Guid JournalId, TenantId TenantId, DateOnly EntryDate, string Description, JournalSource Source, string? SourceKey, Guid? SourceEventId, int SourceSeq,
    IReadOnlyList<JournalLineDraft> Lines, DateTimeOffset RateAt, AuditContext Audit);

/// <summary>
/// Yevmiye yazmanın ortak yolu (elle, otomatik, ters kayıt): dönem kilidi, kur okuma (orta kur), yevmiye kurma, denetim olayı.
/// Hesap geçerliliği çağıranın işidir (<see cref="AccountValidator"/>).
/// </summary>
public sealed class JournalPoster(IPeriodRepository periods, IExchangeRateQuery rates, IJournalRepository journals, IAccountingOutbox outbox, IClock clock)
{
    public Task<bool> IsClosed(TenantId tenantId, DateOnly date, CancellationToken ct) => periods.IsClosed(tenantId, date, ct);

    public Task<Journal?> Find(TenantId tenantId, Guid journalId, CancellationToken ct) => journals.Get(tenantId, journalId, ct);

    public Task<bool> ExistsBySource(TenantId tenantId, Guid sourceEventId, int seq, CancellationToken ct) => journals.ExistsBySource(tenantId, sourceEventId, seq, ct);

    /// <summary>Kurar ve saklar (elle yazım yolu).</summary>
    public async Task<Result<Journal>> Post(PostingRequest request, CancellationToken ct)
    {
        var built = await Build(request, ct);
        if (built.IsSuccess)
        {
            Store(built.Value, request.Audit);
        }

        return built;
    }

    /// <summary>Dönem kilidi, kur ve denge kurallarıyla yevmiyeyi KURAR ama saklamaz; saklama çağıranın kararıdır (<see cref="Store(Journal, AuditContext)"/>).</summary>
    public async Task<Result<Journal>> Build(PostingRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await periods.IsClosed(request.TenantId, request.EntryDate, ct))
        {
            return AccountingErrors.PeriodClosed;
        }

        var table = new Dictionary<string, decimal> { [SupportedCurrencies.Base] = 1m };
        foreach (var currency in request.Lines.Select(l => l.Currency?.Trim().ToUpperInvariant()).Distinct())
        {
            if (currency is null || table.ContainsKey(currency) || !SupportedCurrencies.IsSupported(currency))
            {
                continue;
            }

            var rate = await rates.RateAt(request.TenantId, currency, request.RateAt, ct);
            if (rate is not null && rate.Buy > 0 && rate.Sell > 0)
            {
                table[currency] = Math.Round((rate.Buy + rate.Sell) / 2m, 6, MidpointRounding.AwayFromZero);
            }
        }

        var journal = Journal.Post(
            request.JournalId, request.TenantId, request.EntryDate, request.Description, request.Source, request.SourceKey, request.SourceEventId,
            request.SourceSeq, request.Lines, table, request.Audit, clock.UtcNow);
        return journal;
    }

    /// <summary>Hazır kurulmuş yevmiyeyi (ters kayıt) dönem kilidini kontrol ederek saklar.</summary>
    public async Task<Result> Record(Journal journal, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(journal);
        if (await periods.IsClosed(journal.TenantId, journal.EntryDate, ct))
        {
            return AccountingErrors.PeriodClosed;
        }

        Store(journal, journal.Audit);
        return Result.Success();
    }

    public void Store(Journal journal, AuditContext audit)
    {
        journals.Add(journal);
        outbox.Add(Changes.Of(journal.TenantId, audit, journal.PostedAt, journal.Id, "JournalPosted", $"{journal.Source} {journal.EntryDate:yyyy-MM-dd}", Changes.Dto(journal)));
    }
}

/// <summary>Satırlardaki hesapların kayıtlı ve aktif olduğunu doğrular (elle ve otomatik kayıt).</summary>
public sealed class AccountValidator(IAccountRepository accounts)
{
    public async Task<Error?> EnsureActive(TenantId tenantId, IEnumerable<string> codes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var wanted = codes.Select(c => c.Trim()).Distinct().ToList();
        var existing = await accounts.ExistingCodes(tenantId, wanted, ct);
        if (wanted.Any(c => !existing.Contains(c)))
        {
            return AccountingErrors.AccountNotFound;
        }

        var active = await accounts.ActiveCodes(tenantId, wanted, ct);
        return wanted.Any(c => !active.Contains(c)) ? AccountingErrors.AccountInactive : null;
    }
}
