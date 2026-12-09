using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Contracts;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class TrackedHotel
{
    public Dictionary<RatePlan, RatePlanRow?> RatePlans { get; } = [];

    public Dictionary<CityLedgerAccount, CityLedgerAccountRow?> CityLedgers { get; } = [];

    public List<Invoice> NewInvoices { get; } = [];

    public List<NightAuditRun> NewNightAudits { get; } = [];
}

internal sealed class RatePlanRepository(HotelDbContext db, TrackedHotel tracked) : IRatePlanRepository
{
    public async Task<RatePlan?> Get(TenantId tenantId, Guid ratePlanId, CancellationToken ct)
    {
        if (tracked.RatePlans.Keys.SingleOrDefault(p => p.TenantId == tenantId && p.Id == ratePlanId) is { } known)
        {
            return known;
        }

        var row = await db.RatePlans.Include(p => p.Seasons).SingleOrDefaultAsync(p => p.TenantId == tenantId.Value && p.Id == ratePlanId, ct);
        if (row is null)
        {
            return null;
        }

        var plan = ToDomain(row);
        tracked.RatePlans[plan] = row;
        return plan;
    }

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => db.RatePlans.AnyAsync(p => p.TenantId == tenantId.Value && p.Code == code, ct);

    public void Add(RatePlan plan) => tracked.RatePlans[plan] = null;

    public async Task<IReadOnlyList<RatePlan>> List(TenantId tenantId, Guid? roomTypeId, CancellationToken ct)
    {
        var query = db.RatePlans.AsNoTracking().Include(p => p.Seasons).Where(p => p.TenantId == tenantId.Value);
        if (roomTypeId is { } type)
        {
            query = query.Where(p => p.RoomTypeId == type);
        }

        return (await query.OrderBy(p => p.Code).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static RatePlan ToDomain(RatePlanRow r) => RatePlan.Restore(
        r.Id, new TenantId(r.TenantId), r.RoomTypeId, r.Code, r.Name, Money.Of(r.BaseRate, r.Currency), r.MinNights, r.Active,
        r.Seasons.Select(s => new RateSeason(s.Id, s.From, s.To, s.Rate, s.MinNights, s.ClosedToArrival, s.ClosedToDeparture)));
}

internal sealed class NightAuditRepository(HotelDbContext db, TrackedHotel tracked) : INightAuditRepository
{
    public async Task<NightAuditRun?> Get(TenantId tenantId, DateOnly businessDate, CancellationToken ct)
    {
        var row = await db.NightAudits.AsNoTracking().SingleOrDefaultAsync(a => a.TenantId == tenantId.Value && a.BusinessDate == businessDate, ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<DateOnly?> LastClosed(TenantId tenantId, CancellationToken ct) =>
        await db.NightAudits.AsNoTracking().Where(a => a.TenantId == tenantId.Value).MaxAsync(a => (DateOnly?)a.BusinessDate, ct);

    public void Add(NightAuditRun run) => tracked.NewNightAudits.Add(run);

    public async Task Lock(TenantId tenantId, CancellationToken ct)
    {
        tracked.Transaction ??= await db.Database.BeginTransactionAsync(ct);
        var key = $"hotel.nightaudit:{tenantId.Value:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    public async Task<IReadOnlyList<NightAuditRun>> List(TenantId tenantId, DateOnly? before, int take, CancellationToken ct)
    {
        var query = db.NightAudits.AsNoTracking().Where(a => a.TenantId == tenantId.Value);
        if (before is { } day)
        {
            query = query.Where(a => a.BusinessDate < day);
        }

        return (await query.OrderByDescending(a => a.BusinessDate).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static NightAuditRun ToDomain(NightAuditRow r) => new(
        r.Id, new TenantId(r.TenantId), r.BusinessDate, r.StaysProcessed, r.NightsPosted, r.NoShows,
        new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId), r.At);
}

internal sealed class InvoiceRepository(HotelDbContext db, TrackedHotel tracked) : IInvoiceRepository
{
    public async Task<Invoice?> Get(TenantId tenantId, Guid invoiceId, CancellationToken ct)
    {
        if (tracked.NewInvoices.Find(i => i.TenantId == tenantId && i.Id == invoiceId) is { } known)
        {
            return known;
        }

        var row = await db.Invoices.AsNoTracking().Include(i => i.Lines).SingleOrDefaultAsync(i => i.TenantId == tenantId.Value && i.Id == invoiceId, ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<Invoice?> FindFor(TenantId tenantId, InvoiceKind kind, Guid folioId, Guid? paymentEntryId, CancellationToken ct)
    {
        var name = kind.ToString();
        var row = await db.Invoices.AsNoTracking().Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.TenantId == tenantId.Value && i.Kind == name && i.FolioId == folioId && i.PaymentEntryId == paymentEntryId, ct);
        return row is null ? null : ToDomain(row);
    }

    public void Add(Invoice invoice) => tracked.NewInvoices.Add(invoice);

    public async Task<IReadOnlyList<Invoice>> List(TenantId tenantId, Guid? folioId, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.Invoices.AsNoTracking().Include(i => i.Lines).Where(i => i.TenantId == tenantId.Value);
        if (folioId is { } folio)
        {
            query = query.Where(i => i.FolioId == folio);
        }

        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(i => i.IssuedAt < at || (i.IssuedAt == at && i.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(i => i.IssuedAt).ThenByDescending(i => i.Id).Take(take + 1).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static Invoice ToDomain(InvoiceRow r) => Invoice.Restore(
        r.Id, new TenantId(r.TenantId), Enum.Parse<InvoiceKind>(r.Kind), r.Sequence, r.FolioId, r.ReservationId, r.PaymentEntryId, r.Currency, r.BillToName, r.BillToTaxNo,
        r.BusinessDate, r.IssuedAt, new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId),
        r.Lines.OrderBy(l => l.No).Select(l => new InvoiceLine(l.No, l.Kind, l.Description, l.Quantity, l.Gross, l.TaxRatePercent, l.Tax)));
}

/// <summary>
/// Boşluksuz numara: sayaç satırı, belgeyle AYNI işlemde (tracked.Transaction) INSERT ... ON CONFLICT DO UPDATE ile artırılır ve işlem boyunca kilitli kalır;
/// aynı seride eşzamanlı kesim sıraya girer, işlem geri alınırsa sayaç da geri alınır (numara boşa çıkmaz).
/// </summary>
internal sealed class InvoiceNumbering(HotelDbContext db, TrackedHotel tracked) : IInvoiceNumbering
{
    public async Task<long> Next(TenantId tenantId, string series, CancellationToken ct)
    {
        tracked.Transaction ??= await db.Database.BeginTransactionAsync(ct);
        var connection = db.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.Transaction = tracked.Transaction.GetDbTransaction();
        command.CommandText = "INSERT INTO hotel.invoice_counters (tenant_id, series, last_number) VALUES (@t, @s, 1) "
            + "ON CONFLICT (tenant_id, series) DO UPDATE SET last_number = hotel.invoice_counters.last_number + 1 RETURNING last_number";
        var t = command.CreateParameter();
        t.ParameterName = "t";
        t.Value = tenantId.Value;
        command.Parameters.Add(t);
        var s = command.CreateParameter();
        s.ParameterName = "s";
        s.Value = series;
        command.Parameters.Add(s);
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
    }
}

internal sealed class CityLedgerRepository(HotelDbContext db, TrackedHotel tracked) : ICityLedgerRepository
{
    public async Task<CityLedgerAccount?> Get(TenantId tenantId, Guid accountId, CancellationToken ct)
    {
        if (tracked.CityLedgers.Keys.SingleOrDefault(a => a.TenantId == tenantId && a.Id == accountId) is { } known)
        {
            return known;
        }

        var row = await db.CityLedgerAccounts.Include(a => a.Entries).SingleOrDefaultAsync(a => a.TenantId == tenantId.Value && a.Id == accountId, ct);
        if (row is null)
        {
            return null;
        }

        var account = CityLedgerAccount.Restore(
            row.Id, new TenantId(row.TenantId), row.Code, row.Name, row.Currency,
            row.Entries.OrderBy(e => e.At).Select(e => new CityLedgerEntry(
                e.Id, Enum.Parse<EntryDirection>(e.Direction), Enum.Parse<CityLedgerEntryKind>(e.Kind), Money.Of(e.Amount, row.Currency), e.FolioId, e.Method,
                new AuditContext(new UserId(e.ActorId), e.Terminal, ReasonCode.Of(e.ReasonCode), e.CorrelationId), e.At)));
        tracked.CityLedgers[account] = row;
        return account;
    }

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => db.CityLedgerAccounts.AnyAsync(a => a.TenantId == tenantId.Value && a.Code == code, ct);

    public void Add(CityLedgerAccount account) => tracked.CityLedgers[account] = null;

    public async Task<IReadOnlyList<(Guid Id, string Code, string Name, string Currency, decimal Balance)>> ListWithBalance(TenantId tenantId, CancellationToken ct)
    {
        var debit = nameof(EntryDirection.Debit);
        var rows = await db.CityLedgerAccounts.AsNoTracking().Where(a => a.TenantId == tenantId.Value).OrderBy(a => a.Code)
            .Select(a => new
            {
                a.Id, a.Code, a.Name, a.Currency,
                Balance = db.CityLedgerEntries.Where(e => e.TenantId == a.TenantId && e.AccountId == a.Id).Sum(e => (decimal?)(e.Direction == debit ? e.Amount : -e.Amount)) ?? 0m,
            }).ToListAsync(ct);
        return rows.Select(r => (r.Id, r.Code, r.Name, r.Currency, r.Balance)).ToList();
    }

    public async Task<IReadOnlyList<CityLedgerEntry>> RecentEntries(TenantId tenantId, Guid accountId, int take, CancellationToken ct)
    {
        var currency = await db.CityLedgerAccounts.AsNoTracking().Where(a => a.TenantId == tenantId.Value && a.Id == accountId).Select(a => a.Currency).SingleAsync(ct);
        var rows = await db.CityLedgerEntries.AsNoTracking().Where(e => e.TenantId == tenantId.Value && e.AccountId == accountId).OrderByDescending(e => e.At).ThenByDescending(e => e.Id).Take(take).ToListAsync(ct);
        return rows.Select(e => new CityLedgerEntry(
            e.Id, Enum.Parse<EntryDirection>(e.Direction), Enum.Parse<CityLedgerEntryKind>(e.Kind), Money.Of(e.Amount, currency), e.FolioId, e.Method,
            new AuditContext(new UserId(e.ActorId), e.Terminal, ReasonCode.Of(e.ReasonCode), e.CorrelationId), e.At)).ToList();
    }
}

internal sealed partial class HotelUnitOfWork
{
    private void SyncBilling()
    {
        foreach (var (plan, existing) in tracked.RatePlans.ToList())
        {
            var row = existing ?? db.RatePlans.Add(new RatePlanRow
            {
                TenantId = plan.TenantId.Value, Id = plan.Id, RoomTypeId = plan.RoomTypeId, Code = plan.Code, Name = plan.Name, Currency = plan.Currency,
                BaseRate = plan.BaseRate.Amount, MinNights = plan.MinNights,
            }).Entity;
            tracked.RatePlans[plan] = row;
            row.Active = plan.Active;
            if (plan.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            foreach (var s in plan.NewSeasons)
            {
                row.Seasons.Add(new RateSeasonRow
                {
                    TenantId = plan.TenantId.Value, Id = s.Id, RatePlanId = plan.Id, From = s.From, To = s.To, Rate = s.Rate, MinNights = s.MinNights,
                    ClosedToArrival = s.ClosedToArrival, ClosedToDeparture = s.ClosedToDeparture,
                });
            }

            PublishChanges(plan.TenantId, "RatePlan", plan.Id, plan.PendingChanges);
            plan.ClearPendingChanges();
        }

        foreach (var run in tracked.NewNightAudits)
        {
            db.NightAudits.Add(new NightAuditRow
            {
                TenantId = run.TenantId.Value, BusinessDate = run.BusinessDate, Id = run.Id, StaysProcessed = run.StaysProcessed, NightsPosted = run.NightsPosted, NoShows = run.NoShows,
                ActorId = run.Audit.Actor.Value, Terminal = run.Audit.Terminal, ReasonCode = run.Audit.Reason.Value, CorrelationId = run.Audit.CorrelationId, At = run.At,
            });
            Add(new HotelChangedV1(
                Guid.NewGuid(), run.Audit.CorrelationId, run.At, run.TenantId, run.Audit, "NightAudit", run.Id, "Closed",
                $"{run.BusinessDate:yyyy-MM-dd} konaklama {run.StaysProcessed} gece {run.NightsPosted} no-show {run.NoShows}"));
        }

        tracked.NewNightAudits.Clear();

        foreach (var invoice in tracked.NewInvoices)
        {
            db.Invoices.Add(new InvoiceRow
            {
                TenantId = invoice.TenantId.Value, Id = invoice.Id, Kind = invoice.Kind.ToString(), Series = invoice.Series, Sequence = invoice.Sequence, FolioId = invoice.FolioId,
                ReservationId = invoice.ReservationId, PaymentEntryId = invoice.PaymentEntryId, Currency = invoice.Currency, BillToName = invoice.BillToName, BillToTaxNo = invoice.BillToTaxNo,
                BusinessDate = invoice.BusinessDate, IssuedAt = invoice.IssuedAt, ActorId = invoice.Audit.Actor.Value, Terminal = invoice.Audit.Terminal,
                ReasonCode = invoice.Audit.Reason.Value, CorrelationId = invoice.Audit.CorrelationId,
                Lines = invoice.Lines.Select(l => new InvoiceLineRow
                {
                    TenantId = invoice.TenantId.Value, InvoiceId = invoice.Id, No = l.No, Kind = l.Kind, Description = l.Description, Quantity = l.Quantity, Gross = l.Gross,
                    TaxRatePercent = l.TaxRatePercent, Tax = l.Tax,
                }).ToList(),
            });
            PublishChanges(invoice.TenantId, "Invoice", invoice.Id, invoice.PendingChanges);
            Add(new HotelInvoiceIssuedV1(
                Guid.NewGuid(), invoice.Audit.CorrelationId, invoice.IssuedAt, invoice.TenantId, invoice.Audit, invoice.Id, invoice.Kind.ToString(), invoice.Number, invoice.FolioId,
                invoice.Currency, invoice.Gross, invoice.Tax));
            invoice.ClearPendingChanges();
        }

        tracked.NewInvoices.Clear();

        foreach (var (account, existing) in tracked.CityLedgers.ToList())
        {
            var row = existing ?? db.CityLedgerAccounts.Add(new CityLedgerAccountRow
            {
                TenantId = account.TenantId.Value, Id = account.Id, Code = account.Code, Name = account.Name, Currency = account.Currency,
            }).Entity;
            tracked.CityLedgers[account] = row;
            if (account.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            foreach (var e in account.NewEntries)
            {
                row.Entries.Add(new CityLedgerEntryRow
                {
                    TenantId = account.TenantId.Value, Id = e.Id, AccountId = account.Id, Direction = e.Direction.ToString(), Kind = e.Kind.ToString(), Amount = e.Amount.Amount,
                    FolioId = e.FolioId, Method = e.Method, ActorId = e.Audit.Actor.Value, Terminal = e.Audit.Terminal, ReasonCode = e.Audit.Reason.Value,
                    CorrelationId = e.Audit.CorrelationId, At = e.At,
                });
            }

            foreach (var c in account.PendingChanges)
            {
                var entry = account.NewEntries.FirstOrDefault(e => e.Id == c.Id);
                Add(new HotelCityLedgerChangedV1(
                    DerivedEventId(c.Id), c.Audit.CorrelationId, c.At, account.TenantId, c.Audit, account.Id, c.Kind, entry?.Id, entry?.FolioId, entry?.Method, account.Currency,
                    entry?.Amount.Amount ?? 0m, c.Detail));
            }

            account.ClearPending();
        }
    }

    // Folio ve cari defter aynı işlemde aynı değişiklik kimliğini taşır; outbox kimliği çakışmasın diye cari olayına türetilmiş kimlik verilir.
    private static Guid DerivedEventId(Guid changeId) =>
        new(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"city-ledger:{changeId}")).AsSpan(0, 16));
}
