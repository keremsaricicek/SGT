using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Payroll;

/// <summary>Bordroya girmeyen (ertelenen) onaylı kalem: Kind Advance|Deduction; Reason NoContract|NegativeNet. Kişi bilgisi yalnız personel numarasıdır.</summary>
public sealed record PayrollDeferralView(string Kind, Guid ItemId, int InstallmentNo, string EmployeeNumber, string Currency, decimal Amount, string Reason);

public sealed record PayrollRunView(
    Guid Id, int Year, int Month, string Status, Guid RatesId, Guid RequestedBy, DateTimeOffset RequestedAt, Guid? DecidedBy, DateTimeOffset? PaidAt, IReadOnlyList<PayrollTotalDto> Totals,
    IReadOnlyList<PayrollDeferralView>? Deferrals = null)
{
    public static PayrollRunView From(PayrollRun r) =>
        new(r.Id, r.Year, r.Month, r.Status.ToString(), r.Rates.Id, r.RequestAudit.Actor.Value, r.RequestedAt, r.Decision.DecidedBy?.Value, r.PaidAt,
            r.TotalsByCurrency().Select(t => new PayrollTotalDto(t.Currency, t.Count, t.Gross, t.OvertimePay, t.TroncPay, t.AdvanceDeduction, t.OtherDeduction, t.IncomeTax, t.EmployeeSocial, t.EmployerSocial, t.Net)).ToList(),
            r.Deferrals.Select(d => new PayrollDeferralView(d.Kind, d.ItemId, d.InstallmentNo, d.EmployeeNumber, d.Currency, d.Amount, d.Reason)).ToList());

    public static PayrollRunView From(PayrollRunSummary r) =>
        new(r.Id, r.Year, r.Month, r.Status, r.RatesId, r.RequestedBy, r.RequestedAt, r.DecidedBy, r.PaidAt, r.Totals);
}

public sealed record PayrollLineView(
    int LineNo, Guid EmployeeId, string EmployeeNumber, string Currency, decimal Gross, int OvertimeMinutes, decimal OvertimePay, decimal TroncPay, decimal AdvanceDeduction,
    decimal OtherDeduction, decimal IncomeTax, decimal EmployeeSocial, decimal EmployerSocial, decimal Net);

/// <summary>RequestId koşu kimliğidir (idempotency). Girdiler SQL'de süzülür; oranlar ve satırlar koşuya sabitlenir.</summary>
public sealed record CreatePayrollRunCommand(TenantId TenantId, Guid RequestId, int Year, int Month, AuditContext Audit);

public sealed class CreatePayrollRunHandler(IPayrollRatesRepository rates, IPayrollInputReader reader, IPayrollRunRepository runs, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CreatePayrollRunCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePayrollRunCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await runs.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.Year == command.Year && existing.Month == command.Month ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var today = clock.LocalToday();
        if (!PayrollPeriod.IsValid(command.Year, command.Month) || (command.Year * 12) + command.Month > (today.Year * 12) + today.Month)
        {
            return HrErrors.InvalidPayrollPeriod;
        }

        var active = await rates.Active(command.TenantId, ct);
        if (active is null)
        {
            return HrErrors.RatesNotConfigured;
        }

        if (await runs.ActiveExists(command.TenantId, command.Year, command.Month, ct))
        {
            return HrErrors.PayrollRunExists;
        }

        var inputs = await reader.Read(command.TenantId, active, command.Year, command.Month, ct);
        var at = clock.UtcNow;
        var run = PayrollRun.Create(command.RequestId, command.TenantId, command.Year, command.Month, today, inputs, command.Audit, at);
        if (run.IsFailure)
        {
            return run.Error;
        }

        runs.Add(run.Value);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "PayrollRun", run.Value.Id, "Requested", $"{command.Year}-{command.Month:00} {run.Value.Lines.Count} satır"));
        await unitOfWork.Commit(ct);
        return run.Value.Id;
    }
}

public sealed record DecidePayrollRunCommand(TenantId TenantId, Guid RunId, bool Approve, AuditContext Audit);

/// <summary>İkinci kişi onaylar/reddeder. Onayda oranların oluşturmadan beri değişmediği doğrulanır; ret bağlı kalemleri serbest bırakır (veritabanı).</summary>
public sealed class DecidePayrollRunHandler(IPayrollRatesRepository rates, IPayrollInputReader reader, IPayrollRunRepository runs, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecidePayrollRunCommand>
{
    public async Task<Result> Handle(DecidePayrollRunCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var run = await runs.Get(command.TenantId, command.RunId, ct);
        if (run is null)
        {
            return HrErrors.PayrollRunNotFound;
        }

        var allowed = run.CanDecide(command.Audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (command.Approve)
        {
            var active = await rates.Active(command.TenantId, ct);
            if (active is null || active.Id != run.Rates.Id)
            {
                return HrErrors.RatesChanged;
            }

            // Onayda personel/sözleşme durumu yeniden okunur: oluşturma ile onay arasında işten çıkış, sözleşme bitişi veya brüt değişimi olduysa onaylanmaz.
            var fresh = await reader.Read(command.TenantId, active, run.Year, run.Month, ct);
            var current = fresh.Employees.ToDictionary(e => (e.EmployeeId, e.Currency), e => e.MonthlyGross);
            if (run.Lines.Any(l => l.Gross > 0 && (!current.TryGetValue((l.EmployeeId, l.Currency), out var gross) || gross != l.Gross)))
            {
                return HrErrors.PayrollStaffChanged;
            }
        }

        var at = clock.UtcNow;
        var decided = run.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        runs.Save(run);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "PayrollRun", run.Id, Pay.Verb(command.Approve), $"{run.Year}-{run.Month:00}"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record PayPayrollRunCommand(TenantId TenantId, Guid RunId, AuditContext Audit);

/// <summary>Onaylı koşuyu bir kez ödenmiş yapar ve PayrollPaidV1 yayımlar (Finance/Muhasebe tüketir; İK ledger'a yazmaz). Olay kimliği koşudan deterministiktir.</summary>
public sealed class PayPayrollRunHandler(IPayrollRunRepository runs, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock) : ICommandHandler<PayPayrollRunCommand>
{
    public async Task<Result> Handle(PayPayrollRunCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var run = await runs.Get(command.TenantId, command.RunId, ct);
        if (run is null)
        {
            return HrErrors.PayrollRunNotFound;
        }

        var at = clock.UtcNow;
        var paid = run.MarkPaid(command.Audit, at);
        if (paid.IsFailure)
        {
            return paid;
        }

        runs.Save(run);
        var totals = run.TotalsByCurrency().Select(t => new PayrollTotalDto(t.Currency, t.Count, t.Gross, t.OvertimePay, t.TroncPay, t.AdvanceDeduction, t.OtherDeduction, t.IncomeTax, t.EmployeeSocial, t.EmployerSocial, t.Net)).ToList();
        outbox.Add(new PayrollPaidV1(DeterministicEventId.For(command.TenantId, run.Id, "PayrollPaid"), command.Audit.CorrelationId, at, command.TenantId, command.Audit, run.Id, run.Year, run.Month, totals));
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "PayrollRun", run.Id, "Paid", $"{run.Year}-{run.Month:00}"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetPayrollRunQuery(TenantId TenantId, Guid RunId);

public sealed class GetPayrollRunHandler(IPayrollRunRepository runs) : IQueryHandler<GetPayrollRunQuery, PayrollRunView?>
{
    public async Task<PayrollRunView?> Handle(GetPayrollRunQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var run = await runs.Get(query.TenantId, query.RunId, ct);
        return run is null ? null : PayrollRunView.From(run);
    }
}

public sealed record ListPayrollRunsQuery(TenantId TenantId, DecisionStatus? Status, string? Cursor, int Limit);

public sealed class ListPayrollRunsHandler(IPayrollRunRepository runs) : IQueryHandler<ListPayrollRunsQuery, Result<Page<PayrollRunView>>>
{
    public async Task<Result<Page<PayrollRunView>>> Handle(ListPayrollRunsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await runs.List(query.TenantId, new PayrollRunPageRequest(query.Status, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, x => PayrollRunView.From(x), r => (r.RequestedAt, r.Id));
    }
}

public sealed record ListPayrollLinesQuery(TenantId TenantId, Guid RunId, string? Cursor, int Limit);

public sealed class ListPayrollLinesHandler(IPayrollRunRepository runs) : IQueryHandler<ListPayrollLinesQuery, Result<Page<PayrollLineView>>>
{
    public async Task<Result<Page<PayrollLineView>>> Handle(ListPayrollLinesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (after, valid) = Cursors.ParseNumber(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await runs.Lines(query.TenantId, query.RunId, after, limit + 1, ct);
        var items = rows.Take(limit).ToList();
        return new Page<PayrollLineView>(
            items.Select(x => new PayrollLineView(
                x.LineNo, x.Line.EmployeeId.Value, x.Line.EmployeeNumber, x.Line.Currency, x.Line.Gross, x.Line.OvertimeMinutes, x.Line.OvertimePay, x.Line.TroncPay,
                x.Line.AdvanceDeduction, x.Line.OtherDeduction, x.Line.IncomeTax, x.Line.EmployeeSocial, x.Line.EmployerSocial, x.Line.Net)).ToList(),
            rows.Count > limit ? items[^1].LineNo.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
    }
}
