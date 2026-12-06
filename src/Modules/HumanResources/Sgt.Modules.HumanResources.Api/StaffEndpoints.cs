using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.HumanResources.Application;
using Sgt.Modules.HumanResources.Application.Credentials;
using Sgt.Modules.HumanResources.Application.Documents;
using Sgt.Modules.HumanResources.Application.Employees;
using Sgt.Modules.HumanResources.Domain;
using static Sgt.Modules.HumanResources.Api.ApiSupport;

namespace Sgt.Modules.HumanResources.Api;

public sealed record ContractRequest(string Position, string Department, string Kind, DateOnly? StartDate, DateOnly? EndDate, string Currency, decimal MonthlyGross);

/// <summary>Kişisel veri en az düzeyde tutulur; belge numarası ve telefon şifreli saklanır.</summary>
public sealed record HireEmployeeRequest(
    Guid RequestId, string FirstName, string LastName, DateOnly BirthDate, string Nationality, string DocumentType, string DocumentNumber, string? Phone,
    DateOnly HireDate, ContractRequest Contract, string ReasonCode);

public sealed record UpdateEmployeeRequest(string FirstName, string LastName, DateOnly BirthDate, string Nationality, string DocumentType, string DocumentNumber, string? Phone, string ReasonCode);

public sealed record AnonymizationRequest(Guid RequestId, string ReasonCode);

public sealed record AnonymizationDecisionRequest(bool Approve, string ReasonCode);

public sealed record TerminateEmployeeRequest(DateOnly Date, string ReasonCode);

public sealed record DefineContractRequest(Guid RequestId, ContractRequest Contract, string ReasonCode);

/// <summary>İçerik base64; PDF/JPEG/PNG, en çok 5 MB.</summary>
public sealed record UploadEmployeeDocumentRequest(string Kind, string FileName, string ContentType, string ContentBase64, string ReasonCode);

/// <summary>Etikete kişisel veri veya belge numarası yazmayın.</summary>
public sealed record RecordCredentialRequest(Guid RequestId, string Kind, string Label, DateOnly? IssuedOn, DateOnly ExpiresOn, string ReasonCode);

public sealed record CredentialAlertsRequest(IReadOnlyList<int>? Thresholds, string ReasonCode);

public static partial class HumanResourcesEndpoints
{
    private static ContractData? ToData(ContractRequest? c) =>
        c is not null && TryEnum<ContractKind>(c.Kind, out var kind) ? new ContractData(c.Position, c.Department, kind, c.StartDate, c.EndDate, c.Currency, c.MonthlyGross) : null;

    private static void MapStaff(RouteGroupBuilder api)
    {
        api.MapPost("/employees", async (HireEmployeeRequest body, IRequestContext request, ICommandHandler<HireEmployeeCommand, EmployeeHired> handler, CancellationToken ct) =>
            !TryEnum<IdentityDocumentType>(body.DocumentType, out var docType) ? Invalid("DocumentType")
            : ToData(body.Contract) is not { } contract ? Invalid("Contract.Kind")
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(
                    new HireEmployeeCommand(request.TenantId, body.RequestId,
                        new EmployeeDetails(body.FirstName, body.LastName, body.BirthDate, body.Nationality, docType, body.DocumentNumber, body.Phone), body.HireDate, contract, audit), ct))
                .ToHttp(h => Results.Created($"/api/v1/hr/employees/{h.EmployeeId}", h))))
            .RequirePermission("hr.employees:create").Produces<EmployeeHired>(StatusCodes.Status201Created).ProducesCommandProblems();

        api.MapGet("/employees", async (string? status, string? q, string? number, string? documentType, string? documentNumber, string? cursor, int? limit, IRequestContext request,
            IQueryHandler<ListEmployeesQuery, Result<Page<EmployeeListItem>>> handler, CancellationToken ct) =>
        {
            EmployeeStatus? parsedStatus = null;
            IdentityDocumentType? parsedType = null;
            if (status is not null)
            {
                if (!TryEnum<EmployeeStatus>(status, out var s))
                {
                    return Invalid("status");
                }

                parsedStatus = s;
            }

            if (documentType is not null)
            {
                if (!TryEnum<IdentityDocumentType>(documentType, out var t))
                {
                    return Invalid("documentType");
                }

                parsedType = t;
            }

            return (await handler.Handle(new ListEmployeesQuery(request.TenantId, parsedStatus, q, number, parsedType, documentNumber, cursor, limit ?? 50), ct)).ToHttp(Results.Ok);
        })
            .RequirePermission("hr.employees:view").Produces<Page<EmployeeListItem>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/employees/lookup", async (string? q, string? cursor, int? limit, IRequestContext request,
            IQueryHandler<LookupEmployeesQuery, Result<Page<EmployeeLookupItem>>> handler, CancellationToken ct) =>
            (await handler.Handle(new LookupEmployeesQuery(request.TenantId, q, cursor, limit ?? 20), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.employees:view").Produces<Page<EmployeeLookupItem>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/employees/{employeeId:guid}", async (Guid employeeId, IRequestContext request, IQueryHandler<GetEmployeeQuery, EmployeeView?> handler, CancellationToken ct) =>
            await handler.Handle(new GetEmployeeQuery(request.TenantId, new EmployeeId(employeeId)), ct) is { } view
                ? Results.Ok(view)
                : ResultHttpExtensions.Problem(HrErrors.EmployeeNotFound))
            .RequirePermission("hr.employees:view").Produces<EmployeeView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound).ProducesQueryProblems();

        api.MapPut("/employees/{employeeId:guid}", async (Guid employeeId, UpdateEmployeeRequest body, IRequestContext request, ICommandHandler<UpdateEmployeeCommand> handler, CancellationToken ct) =>
            !TryEnum<IdentityDocumentType>(body.DocumentType, out var docType) ? Invalid("DocumentType")
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new UpdateEmployeeCommand(request.TenantId, new EmployeeId(employeeId),
                    new EmployeeDetails(body.FirstName, body.LastName, body.BirthDate, body.Nationality, docType, body.DocumentNumber, body.Phone), audit), ct)).ToHttp()))
            .RequirePermission("hr.employees:edit").ProducesNoContentCommand();

        api.MapPost("/employees/{employeeId:guid}/terminate", async (Guid employeeId, TerminateEmployeeRequest body, IRequestContext request, ICommandHandler<TerminateEmployeeCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new TerminateEmployeeCommand(request.TenantId, new EmployeeId(employeeId), body.Date, audit), ct)).ToHttp()))
            .RequirePermission("hr.employees:terminate").ProducesNoContentCommand();

        api.MapPost("/employees/{employeeId:guid}/anonymizations", async (Guid employeeId, AnonymizationRequest body, IRequestContext request, ICommandHandler<RequestEmployeeAnonymizationCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestEmployeeAnonymizationCommand(request.TenantId, new EmployeeId(employeeId), body.RequestId, audit), ct))
                    .ToHttp(id => Results.Created($"/api/v1/hr/employees/{employeeId}/anonymizations/{id}", new CreatedId(id)))))
            .RequirePermission("hr.employees:anonymize_request").ProducesCreatedCommand();

        api.MapGet("/employees/{employeeId:guid}/anonymizations", async (Guid employeeId, IRequestContext request, IQueryHandler<ListEmployeeAnonymizationsQuery, IReadOnlyList<EmployeeAnonymizationView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListEmployeeAnonymizationsQuery(request.TenantId, new EmployeeId(employeeId)), ct)))
            .RequirePermission("hr.employees:view").Produces<IReadOnlyList<EmployeeAnonymizationView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/employees/{employeeId:guid}/anonymizations/{requestId:guid}/decision", async (Guid employeeId, Guid requestId, AnonymizationDecisionRequest body, IRequestContext request, ICommandHandler<DecideEmployeeAnonymizationCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideEmployeeAnonymizationCommand(request.TenantId, new EmployeeId(employeeId), requestId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("hr.employees:anonymize_approve").ProducesNoContentCommand();

        api.MapPost("/employees/{employeeId:guid}/contracts", async (Guid employeeId, DefineContractRequest body, IRequestContext request, ICommandHandler<DefineContractCommand, Guid> handler, CancellationToken ct) =>
            ToData(body.Contract) is not { } contract ? Invalid("Contract.Kind")
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DefineContractCommand(request.TenantId, body.RequestId, new EmployeeId(employeeId), contract, audit), ct))
                .ToHttp(id => Created(id, "contracts"))))
            .RequirePermission("hr.contracts:define").ProducesCreatedCommand();

        api.MapGet("/employees/{employeeId:guid}/contracts", async (Guid employeeId, IRequestContext request, IQueryHandler<ListContractsQuery, Result<IReadOnlyList<ContractView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListContractsQuery(request.TenantId, new EmployeeId(employeeId)), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.contracts:view").Produces<IReadOnlyList<ContractView>>(StatusCodes.Status200OK).ProducesCommandProblems();

        MapDocuments(api);
        MapCredentials(api);
    }

    private static void MapDocuments(RouteGroupBuilder api)
    {
        api.MapPost("/employees/{employeeId:guid}/documents", async (Guid employeeId, UploadEmployeeDocumentRequest body, IRequestContext request, ICommandHandler<UploadEmployeeDocumentCommand, Guid> handler, CancellationToken ct) =>
            !TryEnum<EmployeeDocumentKind>(body.Kind, out var kind) ? Invalid("Kind")
            : DecodeBase64(body.ContentBase64) is not { } bytes ? ResultHttpExtensions.Problem(InvalidBase64)
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new UploadEmployeeDocumentCommand(request.TenantId, new EmployeeId(employeeId), kind, body.FileName, body.ContentType, bytes, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/hr/employees/{employeeId}/documents/{id}", new CreatedId(id)))))
            .RequirePermission("hr.documents:upload").ProducesCreatedCommand();

        api.MapGet("/employees/{employeeId:guid}/documents", async (Guid employeeId, IRequestContext request, IQueryHandler<ListEmployeeDocumentsQuery, Result<IReadOnlyList<EmployeeDocumentView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListEmployeeDocumentsQuery(request.TenantId, new EmployeeId(employeeId)), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.documents:view").Produces<IReadOnlyList<EmployeeDocumentView>>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapGet("/employees/{employeeId:guid}/documents/{documentId:guid}/content", async (Guid employeeId, Guid documentId, string reasonCode, IRequestContext request, ICommandHandler<DownloadEmployeeDocumentCommand, EmployeeDocumentFile> handler, CancellationToken ct) =>
            await WithReason(reasonCode, request, async audit =>
                (await handler.Handle(new DownloadEmployeeDocumentCommand(request.TenantId, new EmployeeId(employeeId), documentId, audit), ct))
                .ToHttp(f => Results.File(f.Content, f.ContentType, f.FileName))))
            .RequirePermission("hr.documents:download").Produces<byte[]>(StatusCodes.Status200OK, "application/octet-stream").ProducesCommandProblems();

        api.MapPost("/employees/{employeeId:guid}/documents/{documentId:guid}/archive", async (Guid employeeId, Guid documentId, HrReasonRequest body, IRequestContext request, ICommandHandler<ArchiveEmployeeDocumentCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ArchiveEmployeeDocumentCommand(request.TenantId, new EmployeeId(employeeId), documentId, audit), ct)).ToHttp()))
            .RequirePermission("hr.documents:archive").ProducesNoContentCommand();
    }

    private static void MapCredentials(RouteGroupBuilder api)
    {
        api.MapPost("/employees/{employeeId:guid}/credentials", async (Guid employeeId, RecordCredentialRequest body, IRequestContext request, ICommandHandler<RecordCredentialCommand, Guid> handler, CancellationToken ct) =>
            !TryEnum<CredentialKind>(body.Kind, out var kind) ? Invalid("Kind")
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RecordCredentialCommand(request.TenantId, body.RequestId, new EmployeeId(employeeId), kind, body.Label, body.IssuedOn, body.ExpiresOn, audit), ct))
                .ToHttp(id => Created(id, "credentials"))))
            .RequirePermission("hr.credentials:record").ProducesCreatedCommand();

        api.MapGet("/employees/{employeeId:guid}/credentials", async (Guid employeeId, IRequestContext request, IQueryHandler<ListCredentialsQuery, Result<IReadOnlyList<CredentialView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListCredentialsQuery(request.TenantId, new EmployeeId(employeeId)), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.credentials:view").Produces<IReadOnlyList<CredentialView>>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/credential-alerts/run", async (CredentialAlertsRequest body, IRequestContext request, ICommandHandler<PublishCredentialAlertsCommand, CredentialAlertsPublished> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new PublishCredentialAlertsCommand(request.TenantId, body.Thresholds, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("hr.credential_alerts:run").Produces<CredentialAlertsPublished>(StatusCodes.Status200OK).ProducesCommandProblems();
    }
}
