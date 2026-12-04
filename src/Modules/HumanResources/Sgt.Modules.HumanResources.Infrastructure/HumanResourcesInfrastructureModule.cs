using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.HumanResources.Application;
using Sgt.Modules.HumanResources.Application.Credentials;
using Sgt.Modules.HumanResources.Application.Documents;
using Sgt.Modules.HumanResources.Application.Employees;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Infrastructure.Persistence;

namespace Sgt.Modules.HumanResources.Infrastructure;

/// <summary>İK kayıtları. Host, <see cref="IPersonalDataProtector"/> kaydını ayrıca yapar (ADR-0005).</summary>
public static class HumanResourcesInfrastructureModule
{
    public static IServiceCollection AddHumanResourcesModule(this IServiceCollection services, string connectionString, string? documentRoot, bool allowTemporaryDocumentRoot = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddDbContext<HrDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", HrDbContext.Schema))
            .UseSnakeCaseNamingConvention());

        services.AddOutbox<HrDbContext>("HumanResources");
        services.AddIntegrationEventType<StaffChangedV1>();
        services.AddIntegrationEventType<StaffCredentialExpiringV1>();

        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<IEmployeeDocumentRepository, EmployeeDocumentRepository>();
        services.AddScoped<ICredentialRepository, CredentialRepository>();
        services.AddScoped<IHrOutbox, HrOutbox>();
        services.AddScoped<IHrUnitOfWork, HrUnitOfWork>();
        services.AddScoped<IHiringGuard, OpenHiringGuard>();
        services.AddSingleton<IEmployeeDocumentStore>(new FileSystemEmployeeDocumentStore(DocumentRootPolicy.Resolve(documentRoot, allowTemporaryDocumentRoot)));

        services.AddScoped<ICommandHandler<HireEmployeeCommand, EmployeeHired>, HireEmployeeHandler>();
        services.AddScoped<ICommandHandler<UpdateEmployeeCommand>, UpdateEmployeeHandler>();
        services.AddScoped<ICommandHandler<TerminateEmployeeCommand>, TerminateEmployeeHandler>();
        services.AddScoped<ICommandHandler<DefineContractCommand, Guid>, DefineContractHandler>();
        services.AddScoped<IQueryHandler<GetEmployeeQuery, EmployeeView?>, GetEmployeeHandler>();
        services.AddScoped<IQueryHandler<ListEmployeesQuery, Result<Page<EmployeeListItem>>>, ListEmployeesHandler>();
        services.AddScoped<IQueryHandler<ListContractsQuery, Result<IReadOnlyList<ContractView>>>, ListContractsHandler>();

        services.AddScoped<ICommandHandler<UploadEmployeeDocumentCommand, Guid>, UploadEmployeeDocumentHandler>();
        services.AddScoped<ICommandHandler<DownloadEmployeeDocumentCommand, EmployeeDocumentFile>, DownloadEmployeeDocumentHandler>();
        services.AddScoped<ICommandHandler<ArchiveEmployeeDocumentCommand>, ArchiveEmployeeDocumentHandler>();
        services.AddScoped<IQueryHandler<ListEmployeeDocumentsQuery, Result<IReadOnlyList<EmployeeDocumentView>>>, ListEmployeeDocumentsHandler>();

        services.AddScoped<ICommandHandler<RecordCredentialCommand, Guid>, RecordCredentialHandler>();
        services.AddScoped<IQueryHandler<ListCredentialsQuery, Result<IReadOnlyList<CredentialView>>>, ListCredentialsHandler>();
        services.AddScoped<ICommandHandler<PublishCredentialAlertsCommand, CredentialAlertsPublished>, PublishCredentialAlertsHandler>();
        return services;
    }

    public static Task MigrateHumanResourcesDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<HrDbContext>().Database.MigrateAsync(ct);
    }
}
