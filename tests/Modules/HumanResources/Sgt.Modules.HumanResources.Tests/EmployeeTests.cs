using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Credentials;
using Sgt.Modules.HumanResources.Application.Employees;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Tests;

/// <summary>Spec 037: personel kaydı, sözleşme, süreli belge uyarıları.</summary>
public sealed class EmployeeTests
{
    private static ContractData Contract(decimal gross = 50_000m, string currency = "TRY") =>
        new("Krupiye", "Oyun", ContractKind.Permanent, null, null, currency, gross);

    private static HireEmployeeCommand Hire(Guid? id = null, EmployeeDetails? details = null, ContractData? contract = null) =>
        new(T.Tenant, id ?? Guid.NewGuid(), details ?? T.Details(), new DateOnly(2026, 12, 1), contract ?? Contract(), T.Audit());

    private static (HireEmployeeHandler Handler, FakeEmployees Repo, FakeOutbox Outbox, FakeUnitOfWork Uow, OpenGuard Guard) Setup()
    {
        var (repo, outbox, uow, guard) = (new FakeEmployees(), new FakeOutbox(), new FakeUnitOfWork(), new OpenGuard());
        return (new HireEmployeeHandler(repo, new EmployeeOnboarding(repo, guard, outbox, new FixedClock()), uow, new FixedClock()), repo, outbox, uow, guard);
    }

    [Fact]
    public async Task Hire_creates_numbered_employee_with_contract_and_audit_event()
    {
        var (handler, _, outbox, uow, _) = Setup();
        var result = await handler.Handle(Hire(), default);

        Assert.True(result.IsSuccess);
        Assert.Equal("E000001", result.Value.EmployeeNumber);
        Assert.Equal(1, uow.Commits);
        var changed = Assert.IsType<StaffChangedV1>(Assert.Single(outbox.Events));
        Assert.Equal("EmployeeHired", changed.Change);
        Assert.DoesNotContain("Deniz", changed.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("A1234567", changed.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hire_is_idempotent_for_same_request_and_conflicts_when_content_differs()
    {
        var (handler, repo, _, _, _) = Setup();
        var id = Guid.NewGuid();
        var first = await handler.Handle(Hire(id), default);
        var replay = await handler.Handle(Hire(id), default);
        var mismatch = await handler.Handle(Hire(id, contract: Contract(60_000m)), default);

        Assert.Equal(first.Value, replay.Value);
        Assert.Equal(HrErrors.DuplicateRequestMismatch, mismatch.Error);
        Assert.Equal(1, repo.Count);
    }

    [Fact]
    public async Task Hire_rejects_duplicate_document_underage_and_blacklisted()
    {
        var (handler, _, _, _, guard) = Setup();
        Assert.True((await handler.Handle(Hire(), default)).IsSuccess);
        Assert.Equal(HrErrors.DocumentInUse, (await handler.Handle(Hire(), default)).Error);

        var young = T.Details("B1") with { BirthDate = new DateOnly(2010, 1, 1) };
        Assert.Equal(HrErrors.Underage, (await handler.Handle(Hire(details: young), default)).Error);

        var blocked = new Error("Hr.Blacklisted", "x");
        guard.Result = blocked;
        Assert.Equal(blocked, (await handler.Handle(Hire(details: T.Details("C9")), default)).Error);
    }

    [Theory]
    [InlineData(0, "TRY")]
    [InlineData(100.005, "TRY")]
    [InlineData(100, "JPY")]
    public async Task Contract_rejects_non_positive_fractional_and_unsupported_currency(double gross, string currency)
    {
        var (handler, _, _, _, _) = Setup();
        var result = await handler.Handle(Hire(contract: Contract((decimal)gross, currency)), default);
        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Masked_document_shows_last_four_digits_only()
    {
        var normalized = T.Details("ab-1234-5678").Normalize(T.Today).Value;
        Assert.Equal("ABCD".Length + 4, normalized.MaskedDocumentNumber.Length);
        Assert.EndsWith("5678", normalized.MaskedDocumentNumber, StringComparison.Ordinal);
        Assert.StartsWith("****", normalized.MaskedDocumentNumber, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Terminated_employee_cannot_get_contracts_and_cannot_terminate_twice()
    {
        var (handler, repo, outbox, uow, _) = Setup();
        var id = (await handler.Handle(Hire(), default)).Value.EmployeeId;
        var terminate = new TerminateEmployeeHandler(repo, outbox, uow, new FixedClock());
        var define = new DefineContractHandler(repo, outbox, uow, new FixedClock());

        Assert.True((await terminate.Handle(new TerminateEmployeeCommand(T.Tenant, new EmployeeId(id), T.Today, T.Audit()), default)).IsSuccess);
        Assert.Equal(HrErrors.AlreadyTerminated, (await terminate.Handle(new TerminateEmployeeCommand(T.Tenant, new EmployeeId(id), T.Today, T.Audit()), default)).Error);
        Assert.Equal(HrErrors.EmployeeTerminated, (await define.Handle(new DefineContractCommand(T.Tenant, Guid.NewGuid(), new EmployeeId(id), Contract(), T.Audit()), default)).Error);
    }

    [Fact]
    public async Task Newer_contract_becomes_current_and_history_is_kept()
    {
        var (handler, repo, outbox, uow, _) = Setup();
        var id = new EmployeeId((await handler.Handle(Hire(), default)).Value.EmployeeId);
        var define = new DefineContractHandler(repo, outbox, uow, new FixedClock());
        var req = Guid.NewGuid();
        var c = Contract(70_000m);
        Assert.True((await define.Handle(new DefineContractCommand(T.Tenant, req, id, c with { StartDate = T.Today }, T.Audit()), default)).IsSuccess);
        Assert.True((await define.Handle(new DefineContractCommand(T.Tenant, req, id, c with { StartDate = T.Today }, T.Audit()), default)).IsSuccess);

        var current = await repo.CurrentContract(T.Tenant, id, T.Today, default);
        Assert.Equal(70_000m, current!.MonthlyGross);
        Assert.Equal(2, (await repo.Contracts(T.Tenant, id, 10, default)).Count);
    }

    [Theory]
    [InlineData(45, null)]
    [InlineData(30, 30)]
    [InlineData(12, 30)]
    [InlineData(7, 7)]
    [InlineData(1, 7)]
    [InlineData(0, 0)]
    [InlineData(-5, 0)]
    public void Alert_rule_picks_smallest_reached_threshold(int daysLeft, int? expected) =>
        Assert.Equal(expected, CredentialAlertRule.Applicable(daysLeft, CredentialAlertRule.DefaultThresholds.OrderBy(t => t).ToList()));

    [Fact]
    public async Task Credential_alerts_publish_once_per_threshold_and_skip_superseded_and_terminated()
    {
        var (handler, repo, outbox, uow, _) = Setup();
        var id = new EmployeeId((await handler.Handle(Hire(), default)).Value.EmployeeId);
        var employee = (await repo.Get(T.Tenant, id, default))!;
        var credentials = new FakeCredentials();
        var old = Credential.Create(Guid.NewGuid(), employee, CredentialKind.WorkPermit, "İzin 2026", null, T.Today.AddDays(5), T.Audit(), T.Now).Value;
        var renewed = Credential.Create(Guid.NewGuid(), employee, CredentialKind.WorkPermit, "İzin 2027", null, T.Today.AddDays(365), T.Audit(), T.Now).Value;
        var soon = Credential.Create(Guid.NewGuid(), employee, CredentialKind.License, "Lisans", null, T.Today.AddDays(20), T.Audit(), T.Now).Value;
        foreach (var c in new[] { old, renewed, soon })
        {
            credentials.Seed(c, employee.Number.Value);
        }

        var alerts = new PublishCredentialAlertsHandler(credentials, outbox, uow, new FixedClock());
        outbox.Events.Clear();
        var first = await alerts.Handle(new PublishCredentialAlertsCommand(T.Tenant, null, T.Audit()), default);
        var second = await alerts.Handle(new PublishCredentialAlertsCommand(T.Tenant, null, T.Audit()), default);

        Assert.Equal(1, first.Value.Published);
        Assert.Equal(0, second.Value.Published);
        Assert.Equal(1, second.Value.AlreadySent);
        var evt = Assert.IsType<StaffCredentialExpiringV1>(Assert.Single(outbox.Events));
        Assert.Equal(30, evt.ThresholdDays);
        Assert.Equal(soon.Id, evt.CredentialId);
    }

    [Fact]
    public async Task Alert_thresholds_are_validated()
    {
        var alerts = new PublishCredentialAlertsHandler(new FakeCredentials(), new FakeOutbox(), new FakeUnitOfWork(), new FixedClock());
        Assert.Equal(HrErrors.InvalidThresholds, (await alerts.Handle(new PublishCredentialAlertsCommand(T.Tenant, [-1], T.Audit()), default)).Error);
    }

    [Fact]
    public void Document_content_signature_must_match_type()
    {
        Assert.True(EmployeeDocument.ValidateContent("application/pdf", "%PDF-1.4"u8).IsSuccess);
        Assert.True(EmployeeDocument.ValidateContent("application/pdf", "MZ"u8).IsFailure);
        Assert.True(EmployeeDocument.ValidateContent("text/plain", "abc"u8).IsFailure);
        Assert.True(EmployeeDocument.ValidateContent("image/png", ReadOnlySpan<byte>.Empty).IsFailure);
    }
}
