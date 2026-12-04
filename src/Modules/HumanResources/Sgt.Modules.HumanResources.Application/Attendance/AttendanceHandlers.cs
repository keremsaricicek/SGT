using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Attendance;

public sealed record AssignStaffCardCommand(TenantId TenantId, EmployeeId EmployeeId, string CardNumber, AuditContext Audit);

/// <summary>Personele kart verir; eski aktif kart iptal edilir. Kart tenant içinde benzersizdir (kör indeks). Aynı kart tekrar verilirse etkisiz.</summary>
public sealed class AssignStaffCardHandler(IEmployeeRepository employees, IStaffCardRepository cards, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<AssignStaffCardCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AssignStaffCardCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var number = StaffCardNumber.Parse(command.CardNumber);
        if (number.IsFailure)
        {
            return number.Error;
        }

        var current = await cards.ActiveFor(command.TenantId, employee.Id, ct);
        if (current is not null && current.Number == number.Value)
        {
            return current.Id;
        }

        if (await cards.ActiveOwner(command.TenantId, number.Value, ct) is not null)
        {
            return HrErrors.CardInUse;
        }

        var at = clock.UtcNow;
        var card = StaffCard.Issue(Guid.NewGuid(), employee, number.Value, command.Audit, at);
        if (card.IsFailure)
        {
            return card.Error;
        }

        if (current is not null)
        {
            current.Cancel();
            cards.SaveCancel(current);
        }

        cards.Add(card.Value);
        outbox.Add(Staff.Changed(employee, command.Audit, at, card.Value.Id, "CardAssigned"));
        await unitOfWork.Commit(ct);
        return card.Value.Id;
    }
}

public sealed record CancelStaffCardCommand(TenantId TenantId, EmployeeId EmployeeId, AuditContext Audit);

public sealed class CancelStaffCardHandler(IEmployeeRepository employees, IStaffCardRepository cards, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CancelStaffCardCommand>
{
    public async Task<Result> Handle(CancelStaffCardCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var card = await cards.ActiveFor(command.TenantId, employee.Id, ct);
        if (card is null)
        {
            return HrErrors.CardNotRecognized;
        }

        card.Cancel();
        cards.SaveCancel(card);
        outbox.Add(Staff.Changed(employee, command.Audit, clock.UtcNow, card.Id, "CardCancelled"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Kart numarasından personeli bulur; numara verilmediyse terminaldeki okuyucudan okur (cihaz-bağımsız port).</summary>
public sealed class CardResolver(IStaffCardRepository cards, IStaffCardReader reader)
{
    public async Task<Result<EmployeeId>> Resolve(TenantId tenantId, string? cardNumber, string terminal, CancellationToken ct)
    {
        var raw = cardNumber;
        if (string.IsNullOrWhiteSpace(raw))
        {
            var read = await reader.Read(terminal, ct);
            if (read.IsFailure)
            {
                return read.Error;
            }

            raw = read.Value.CardNumber;
        }

        var number = StaffCardNumber.Parse(raw);
        if (number.IsFailure)
        {
            return HrErrors.CardNotRecognized;
        }

        return await cards.ActiveOwner(tenantId, number.Value, ct) is { } owner ? owner : HrErrors.CardNotRecognized;
    }
}

public sealed record AttendanceResult(Guid Id, string EmployeeNumber, string Direction, DateTimeOffset At);

/// <summary>Devam kaydı yazımı (kart ve elle ortak): idempotent tekrar, sıra denetimi, append-only kayıt.</summary>
public sealed class AttendanceRecorder(IEmployeeRepository employees, IAttendanceRepository attendance, IHrOutbox outbox, IClock clock)
{
    public async Task<Result<AttendanceResult>> Append(
        TenantId tenantId, Guid requestId, EmployeeId employeeId, AttendanceDirection? direction, DateTimeOffset? at, AttendanceSource source, AuditContext audit, CancellationToken ct)
    {
        var employee = await employees.Get(tenantId, employeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var existing = await attendance.Get(tenantId, requestId, ct);
        if (existing is not null)
        {
            return existing.EmployeeId == employee.Id && existing.Source == source && (direction is null || direction == existing.Direction)
                ? new AttendanceResult(existing.Id, employee.Number.Value, existing.Direction.ToString(), existing.At)
                : HrErrors.DuplicateRequestMismatch;
        }

        var now = clock.UtcNow;
        var last = await attendance.Last(tenantId, employee.Id, ct);
        var record = AttendanceRecord.Create(requestId, employee, last, direction ?? AttendanceRecord.NextDirection(last), at ?? now, source, audit, now);
        if (record.IsFailure)
        {
            return record.Error;
        }

        attendance.Add(record.Value);
        outbox.Add(Staff.Changed(employee, audit, now, record.Value.Id, "AttendanceRecorded", $"{record.Value.Direction} {source}"));
        return new AttendanceResult(record.Value.Id, employee.Number.Value, record.Value.Direction.ToString(), record.Value.At);
    }
}

/// <summary>Kartla giriş/çıkış. Direction boşsa son kayda göre sıradaki yön yazılır. Kart verilmezse okuyucudan okunur.</summary>
public sealed record ClockByCardCommand(TenantId TenantId, Guid RequestId, string? CardNumber, AttendanceDirection? Direction, AuditContext Audit);

public sealed class ClockByCardHandler(CardResolver resolver, AttendanceRecorder recorder, IHrUnitOfWork unitOfWork)
    : ICommandHandler<ClockByCardCommand, AttendanceResult>
{
    public async Task<Result<AttendanceResult>> Handle(ClockByCardCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employeeId = await resolver.Resolve(command.TenantId, command.CardNumber, command.Audit.Terminal, ct);
        if (employeeId.IsFailure)
        {
            return employeeId.Error;
        }

        var result = await recorder.Append(command.TenantId, command.RequestId, employeeId.Value, command.Direction, null, AttendanceSource.Card, command.Audit, ct);
        if (result.IsSuccess)
        {
            await unitOfWork.Commit(ct);
        }

        return result;
    }
}

/// <summary>Elle düzeltme: eksik kaydı (ör. çıkış unutuldu) gerçek zamanıyla ekler; mevcut kayıt silinmez/değişmez. Gerekçe zorunludur.</summary>
public sealed record CorrectAttendanceCommand(TenantId TenantId, Guid RequestId, EmployeeId EmployeeId, AttendanceDirection Direction, DateTimeOffset At, AuditContext Audit);

public sealed class CorrectAttendanceHandler(AttendanceRecorder recorder, IHrUnitOfWork unitOfWork) : ICommandHandler<CorrectAttendanceCommand, AttendanceResult>
{
    public async Task<Result<AttendanceResult>> Handle(CorrectAttendanceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var result = await recorder.Append(command.TenantId, command.RequestId, command.EmployeeId, command.Direction, command.At, AttendanceSource.Manual, command.Audit, ct);
        if (result.IsSuccess)
        {
            await unitOfWork.Commit(ct);
        }

        return result;
    }
}

public sealed record AttendanceView(Guid Id, Guid EmployeeId, string Direction, DateTimeOffset At, string Source);

public sealed record ListAttendanceQuery(TenantId TenantId, EmployeeId? EmployeeId, DateTimeOffset From, DateTimeOffset To, string? Cursor, int Limit);

public sealed class ListAttendanceHandler(IAttendanceRepository attendance) : IQueryHandler<ListAttendanceQuery, Result<Page<AttendanceView>>>
{
    public async Task<Result<Page<AttendanceView>>> Handle(ListAttendanceQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid || query.To <= query.From || query.To - query.From > TimeSpan.FromDays(62))
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await attendance.List(query.TenantId, new AttendancePageRequest(query.EmployeeId, query.From, query.To, at, id, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new Page<AttendanceView>(
            items.Select(a => new AttendanceView(a.Id, a.EmployeeId.Value, a.Direction.ToString(), a.At, a.Source.ToString())).ToList(),
            rows.Count > limit ? Cursors.Encode(items[^1].At, items[^1].Id) : null);
    }
}
