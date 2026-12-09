using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Sgt.BuildingBlocks;
using Sgt.Api;
using Sgt.BuildingBlocks.Infrastructure.Locking;
using Sgt.BuildingBlocks.Infrastructure.Security;
using Sgt.BuildingBlocks.Web;
using Sgt.DemoData;
using Sgt.Modules.Accounting.Api;
using Sgt.Modules.Accounting.Infrastructure;
using Sgt.Modules.Hotel.Api;
using Sgt.Modules.Hotel.Infrastructure;
using Sgt.Modules.Notifications.Api;
using Sgt.Modules.Notifications.Infrastructure;
using Sgt.Modules.Slot.Api;
using Sgt.Modules.Slot.Infrastructure;
using Sgt.Modules.HumanResources.Api;
using Sgt.Modules.HumanResources.Infrastructure;
using Sgt.Modules.Assistant.Api;
using Sgt.Modules.Assistant.Infrastructure;
using Sgt.Modules.Audit.Api;
using Sgt.Modules.Audit.Infrastructure;
using Sgt.Modules.CasinoPlayer.Api;
using Sgt.Modules.CasinoPlayer.Infrastructure;
using Sgt.Modules.Configuration.Api;
using Sgt.Modules.Finance.Api;
using Sgt.Modules.Finance.Infrastructure;
using Sgt.Modules.GamingFloor.Api;
using Sgt.Modules.GamingFloor.Infrastructure;
using Sgt.Modules.Configuration.Infrastructure;
using Sgt.Modules.Identity.Api;
using Sgt.Modules.FoodBeverage.Api;
using Sgt.Modules.FoodBeverage.Infrastructure;
using Sgt.Modules.Loyalty.Api;
using Sgt.Modules.Loyalty.Infrastructure;
using Sgt.Modules.Reporting.Api;
using Sgt.Modules.Reporting.Infrastructure;
using Sgt.Modules.Identity.Domain;
using Sgt.Modules.Identity.Infrastructure;

// Tek host: modülleri kaydeder, kendi iş kodu yoktur (docs/kod-kurallari.md 3.2).
var builder = WebApplication.CreateBuilder(args);

// "--seed-demo": demo verisini yükleyip çıkar (Spec 012). Koşullar sağlanmazsa hiçbir şeye dokunmadan 2 ile çıkar.
DemoSeedOptions? demoOptions = null;
if (DemoSeedCommand.IsRequested(args))
{
    var decision = DemoSeedCommand.Evaluate(builder.Environment.EnvironmentName, builder.Configuration, new SystemClock().UtcNow);
    if (decision.Options is null)
    {
        using var loggers = LoggerFactory.Create(l => l.AddConsole());
        return DemoSeedCommand.Refuse(loggers.CreateLogger("Sgt.Api"), decision.Refusal!);
    }

    demoOptions = decision.Options;
}
builder.Host.UseWindowsService(o => o.ServiceName = "SGT API"); // Windows sunucuda servis olarak çalışır (ADR-0007)

builder.Services.AddProblemDetails();
// Web paneli farklı adresten çağırır; izinli adresler yapılandırmadan gelir (Cors:AllowedOrigins).
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(allowedOrigins)
    .AllowAnyMethod()
    .WithHeaders("Authorization", "Content-Type", SgtHeaders.Terminal, SgtHeaders.CorrelationId)));
builder.Services.AddOpenApi("v1", Sgt.Api.OpenApiSchemaIds.Configure); // sözleşme: docs/api/openapi-v1.json (ADR-0006)
// Enum'lar API'de okunabilir metin olarak taşınır (ör. "Passport").
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddExceptionHandler<ConcurrencyConflictHandler>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<Sgt.BuildingBlocks.Printing.IPdfRenderer, Sgt.BuildingBlocks.Infrastructure.Printing.PdfSharpRenderer>();
builder.Services.AddScoped<IRequestContext, HttpRequestContext>();

// Kimlik: Keycloak (OIDC) token'ı doğrulanır; yetki SGT yetki panelindedir (ADR-0003).
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.Authority = builder.Configuration["Authentication:Authority"];
        o.Audience = builder.Configuration["Authentication:Audience"];
        o.MapInboundClaims = false;
        o.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(SgtClaims.Policy, p => p.RequireAuthenticatedUser().RequireClaim(SgtClaims.UserId).RequireClaim(SgtClaims.TenantId));

var connectionString = builder.Configuration.GetConnectionString("Sgt")
    ?? throw new InvalidOperationException("ConnectionStrings:Sgt tanımlı değil.");
builder.Services.AddIdentityModule(connectionString);
if (demoOptions is not null)
{
    // Saat, geçmiş günleri yazabilmek için DemoClock'tur (SystemClock kaydının yerine geçer).
    builder.Services.AddDemoData(new DemoClock(demoOptions.Timeline.SetupStart));
    builder.Services.AddPostgresAdvisoryLock(connectionString);
    builder.Services.AddScoped<IDemoTenantBootstrap, IdentityDemoTenantBootstrap>();
}

builder.Services.AddAuditModule(connectionString);
builder.Services.AddConfigurationModule(connectionString);
// Belge kökü zorunlu; yalnızca geliştirmede ve yalnız-migration çalışmasında (belgeye dokunmaz) geçici dizin.
builder.Services.AddCasinoPlayerModule(
    connectionString, builder.Configuration["CasinoPlayer:DocumentRoot"],
    allowTemporaryDocumentRoot: builder.Environment.IsDevelopment() || args.Contains("--migrate", StringComparer.Ordinal));
builder.Services.AddFinanceModule(connectionString);
// Cihaz kilidi: GamingFloor:DeviceLockout:MaxFailures (vars. 5) ve :LockMinutes (vars. 15).
builder.Services.AddGamingFloorModule(
    connectionString,
    builder.Configuration.GetValue<int?>("GamingFloor:DeviceLockout:MaxFailures"),
    builder.Configuration.GetValue<int?>("GamingFloor:DeviceLockout:LockMinutes"));
builder.Services.AddLoyaltyModule(connectionString);
builder.Services.AddFoodBeverageModule(connectionString);
builder.Services.AddReportingModule(connectionString);
// Casino asistanı: model yerel çalışır (dış servis yok); geçmiş saklama süresi Assistant:HistoryRetentionDays (vars. 30).
builder.Services.AddAssistantModule(
    connectionString, builder.Configuration.GetValue<int?>("Assistant:HistoryRetentionDays"),
    stayNoteRetentionMonths: builder.Configuration.GetValue<int?>("Assistant:StayNoteRetentionMonths"),
    toolCallRetentionMonths: builder.Configuration.GetValue<int?>("Assistant:ToolCallRetentionMonths"));
builder.Services.AddAccountingModule(connectionString, builder.Configuration["Security:AccountingIdKey"]);
// İK belge kökü de zorunlu yapılandırmadır (CasinoPlayer kalıbı); yalnız geliştirmede ve yalnız-migration çalışmasında geçici dizin.
builder.Services.AddHumanResourcesModule(
    connectionString, builder.Configuration["HumanResources:DocumentRoot"],
    allowTemporaryDocumentRoot: builder.Environment.IsDevelopment() || args.Contains("--migrate", StringComparer.Ordinal),
    simulatedCardReader: builder.Configuration.GetValue<bool>("HumanResources:SimulatedCardReader"),
    reportMinGroupSize: builder.Configuration.GetValue<int?>("HumanResources:Report:MinGroupSize"),
    anonymizationRetentionYears: builder.Configuration.GetValue<int?>("HumanResources:AnonymizationRetentionYears"));
builder.Services.AddHotelModule(connectionString);
builder.Services.AddSlotModule(connectionString);
builder.Services.AddNotificationsModule(connectionString);

// Kişisel veri anahtarları secret manager'dan gelir (ADR-0005).
builder.Services.AddSingleton<IPersonalDataProtector>(_ => AesGcmPersonalDataProtector.FromBase64(
    builder.Configuration["Security:PersonalDataKey"], builder.Configuration["Security:BlindIndexKey"]));

var app = builder.Build();

app.UseExceptionHandler();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

if (!app.Environment.IsProduction())
{
    app.MapOpenApi(); // /openapi/v1.json
}

app.MapGet("/health", (IClock clock) => Results.Ok(new { Status = "ok", ServerTimeUtc = clock.UtcNow }));
app.MapIdentityEndpoints();
app.MapAuditEndpoints();
app.MapConfigurationEndpoints();
app.MapCasinoPlayerEndpoints();
app.MapFinanceEndpoints();
app.MapGamingFloorEndpoints();
app.MapLoyaltyEndpoints();
app.MapFoodBeverageEndpoints();
app.MapReportingEndpoints();
app.MapAssistantEndpoints();
app.MapAccountingEndpoints();
app.MapHumanResourcesEndpoints();
app.MapHotelEndpoints();
app.MapSlotEndpoints();
app.MapNotificationsEndpoints();
app.MapOutboxAdminEndpoints();
app.MapApprovalInboxEndpoints();

// "--migrate": yalnızca veritabanı şemasını günceller ve çıkar; üretimde dağıtım adımıdır (ADR-0007).
var migrateOnly = args.Contains("--migrate", StringComparer.Ordinal);
if (migrateOnly || demoOptions is not null || app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.MigrateIdentityDatabase(default);
    await scope.ServiceProvider.MigrateAuditDatabase(default);
    await scope.ServiceProvider.MigrateConfigurationDatabase(default);
    await scope.ServiceProvider.MigrateCasinoPlayerDatabase(default);
    await scope.ServiceProvider.MigrateFinanceDatabase(default);
    await scope.ServiceProvider.MigrateGamingFloorDatabase(default);
    await scope.ServiceProvider.MigrateLoyaltyDatabase(default);
    await scope.ServiceProvider.MigrateFoodBeverageDatabase(default);
    await scope.ServiceProvider.MigrateReportingDatabase(default);
    await scope.ServiceProvider.MigrateAssistantDatabase(default);
    await scope.ServiceProvider.MigrateAccountingDatabase(default);
    await scope.ServiceProvider.MigrateHumanResourcesDatabase(default);
    await scope.ServiceProvider.MigrateHotelDatabase(default);
    await scope.ServiceProvider.MigrateSlotDatabase(default);
    await scope.ServiceProvider.MigrateNotificationsDatabase(default);

    if (migrateOnly)
    {
        return 0;
    }

    if (demoOptions is not null)
    {
        // Lisans + süper admin yalnızca üretici gerçekten yükleyecekse yazılır (IDemoTenantBootstrap); geri kalan modül komutlarıyla.
        return await DemoSeedCommand.Run(scope.ServiceProvider, demoOptions, app.Logger, default);
    }

    var seed = app.Configuration.GetSection("DevelopmentSeed");
    if (Guid.TryParse(seed["TenantId"], out var tenant) && Guid.TryParse(seed["SuperAdminUserId"], out var admin))
    {
        await IdentityDevelopmentSeed.Run(scope.ServiceProvider, new TenantId(tenant), new UserId(admin), [Product.SPlus, Product.SVista, Product.SSlot], default);
        await SlotDevelopmentSeed.Run(scope.ServiceProvider, new TenantId(tenant), new UserId(admin), default);
    }
}

await app.RunAsync();
return 0;

/// <summary>API testlerinin host'u başlatabilmesi için.</summary>
public partial class Program;
