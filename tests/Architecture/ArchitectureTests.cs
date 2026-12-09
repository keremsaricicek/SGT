using System.Reflection;
using System.Runtime.CompilerServices;
using NetArchTest.Rules;
using Xunit;

namespace Sgt.Tests.Architecture;

// K1 (SOLID/OOP) ve K2 (işlev ayrımı + sözleşmeli entegrasyon) kurallarını her build'de denetler.
// Gerekli paketler: xunit, NetArchTest.Rules. Ayrıntı: docs/kod-kurallari.md bölüm 6.
// Yeni bir modül eklendiğinde yalnızca ModuleCatalog'a bir satır eklenir.
public sealed class ArchitectureTests
{
    private static readonly string[] FrameworkNamespaces =
    {
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "Npgsql",
        "Confluent.Kafka",
        "RabbitMQ.Client",
    };

    [Fact]
    public void BuildingBlocks_do_not_depend_on_frameworks_or_modules()
    {
        var result = Types.InAssembly(typeof(Sgt.BuildingBlocks.Money).Assembly)
            .ShouldNot().HaveDependencyOnAny(FrameworkNamespaces.Append("Sgt.Modules").ToArray())
            .GetResult();

        AssertNone(Describe(result, "K1/DIP: BuildingBlocks altyapı ve modül bilmez").ToList());
    }

    [Fact]
    public void Modules_reference_each_other_only_through_contracts()
    {
        var violations = new List<string>();

        foreach (var module in ModuleCatalog.All)
        foreach (var other in ModuleCatalog.All.Where(m => m.Name != module.Name))
        {
            var result = Types.InAssemblies(module.NonContractAssemblies)
                .That().ResideInNamespace(module.RootNamespace)
                .ShouldNot().HaveDependencyOnAny(other.InternalNamespaces)
                .GetResult();

            violations.AddRange(Describe(result,
                $"K2: {module.Name} → {other.Name} iç koduna erişemez; yalnızca {other.Name}.Contracts kullanılır"));
        }

        AssertNone(violations);
    }

    [Fact]
    public void Domain_does_not_depend_on_application_infrastructure_or_frameworks()
    {
        var violations = new List<string>();

        foreach (var module in ModuleCatalog.All)
        {
            var forbidden = FrameworkNamespaces
                .Append($"{module.RootNamespace}.Application")
                .Append($"{module.RootNamespace}.Infrastructure")
                .Append($"{module.RootNamespace}.Api")
                .ToArray();

            var result = Types.InAssembly(module.Domain)
                .That().ResideInNamespace(module.RootNamespace)
                .ShouldNot().HaveDependencyOnAny(forbidden)
                .GetResult();

            violations.AddRange(Describe(result, $"K1/DIP: {module.Name}.Domain altyapı ve üst katmanları bilmez"));
        }

        AssertNone(violations);
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_frameworks()
    {
        var violations = new List<string>();

        foreach (var module in ModuleCatalog.All)
        {
            var forbidden = FrameworkNamespaces
                .Append($"{module.RootNamespace}.Infrastructure")
                .Append($"{module.RootNamespace}.Api")
                .ToArray();

            var result = Types.InAssembly(module.Application)
                .That().ResideInNamespace(module.RootNamespace)
                .ShouldNot().HaveDependencyOnAny(forbidden)
                .GetResult();

            violations.AddRange(Describe(result, $"K1/DIP: {module.Name}.Application yalnızca soyutlamalara bağlıdır"));
        }

        AssertNone(violations);
    }

    [Fact]
    public void Contracts_are_pure()
    {
        var violations = new List<string>();
        var allInternal = ModuleCatalog.All.SelectMany(m => m.InternalNamespaces).ToArray();

        foreach (var module in ModuleCatalog.All)
        {
            var result = Types.InAssembly(module.Contracts)
                .That().ResideInNamespace(module.RootNamespace)
                .ShouldNot().HaveDependencyOnAny(allInternal.Concat(FrameworkNamespaces).ToArray())
                .GetResult();

            violations.AddRange(Describe(result, $"K2: {module.Name}.Contracts hiçbir modülün iç koduna bağlı olamaz"));
        }

        AssertNone(violations);
    }

    [Fact]
    public void DemoData_writes_only_through_module_contracts_and_application_commands()
    {
        // Spec 012: demo verisi modül komut handler'larıyla yazılır; DbContext/tablo erişimi (Infrastructure) ve HTTP katmanı (Api) yasak.
        var forbidden = ModuleCatalog.All
            .SelectMany(m => new[] { $"{m.RootNamespace}.Infrastructure", $"{m.RootNamespace}.Api" })
            .Append("Microsoft.EntityFrameworkCore")
            .Append("Npgsql")
            .ToArray();

        var result = Types.InAssembly(typeof(Sgt.DemoData.AssemblyMarker).Assembly)
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

        AssertNone(Describe(result, "K2: Sgt.DemoData modüllerin Infrastructure/Api koduna erişemez").ToList());
    }

    [Fact]
    public void Only_DemoData_uses_outbox_drainers()
    {
        // Anında boşaltma yalnızca demo verisi içindir; üretim kodu olayları arka plan servisiyle dağıtır (Spec 012).
        string[] drainerTypes =
        [
            "Sgt.BuildingBlocks.Infrastructure.Messaging.IOutboxDrainer",
            "Sgt.BuildingBlocks.Infrastructure.Messaging.OutboxDrainers",
            "Sgt.BuildingBlocks.Infrastructure.Messaging.OutboxDrainer`1",
            "Sgt.BuildingBlocks.Infrastructure.Messaging.OutboxDrainerRegistration",
        ];
        var assemblies = ModuleCatalog.All
            .SelectMany(m => new[] { m.Contracts, m.Domain, m.Application, m.Infrastructure, m.Api })
            .Append(typeof(Sgt.BuildingBlocks.Web.SgtHeaders).Assembly)
            .Append(typeof(Sgt.Api.IdentityDemoTenantBootstrap).Assembly);

        var result = Types.InAssemblies(assemblies)
            .ShouldNot().HaveDependencyOnAny(drainerTypes)
            .GetResult();

        AssertNone(Describe(result, "Spec 012: IOutboxDrainer yalnızca Sgt.DemoData'dan kullanılır").ToList());
    }

    [Fact]
    public void Domain_types_do_not_expose_public_setters()
    {
        var violations = ModuleCatalog.All
            .SelectMany(m => m.Domain.GetTypes())
            .Where(t => !t.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
            .SelectMany(t => t
                .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(p => p.SetMethod is { IsPublic: true } && !IsInitOnly(p))
                .Select(p => $"[K1/kapsülleme] {t.FullName}.{p.Name}: public set yasak; durumu davranış metoduyla değiştirin"))
            .ToList();

        AssertNone(violations);
    }

    private static bool IsInitOnly(PropertyInfo property) =>
        property.SetMethod!.ReturnParameter
            .GetRequiredCustomModifiers()
            .Contains(typeof(IsExternalInit));

    private static IEnumerable<string> Describe(TestResult result, string rule) =>
        result.IsSuccessful
            ? Enumerable.Empty<string>()
            : (result.FailingTypeNames ?? Array.Empty<string>()).Select(type => $"[{rule}] {type}");

    private static void AssertNone(List<string> violations) =>
        Assert.True(violations.Count == 0,
            "Kod kuralı ihlali:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
}

public sealed record ModuleAssemblies(
    string Name,
    Assembly Contracts,
    Assembly Domain,
    Assembly Application,
    Assembly Infrastructure,
    Assembly Api)
{
    public string RootNamespace => $"Sgt.Modules.{Name}";

    public Assembly[] NonContractAssemblies => new[] { Domain, Application, Infrastructure, Api };

    public string[] InternalNamespaces => new[]
    {
        $"{RootNamespace}.Domain",
        $"{RootNamespace}.Application",
        $"{RootNamespace}.Infrastructure",
        $"{RootNamespace}.Api",
    };
}

internal static class ModuleCatalog
{
    // Her modül projesinde boş bir "AssemblyMarker" sınıfı bulunur. Modül eklendikçe satır eklenir:
    //
    // new("Hotel",
    //     typeof(Sgt.Modules.Hotel.Contracts.AssemblyMarker).Assembly,
    //     typeof(Sgt.Modules.Hotel.Domain.AssemblyMarker).Assembly,
    //     typeof(Sgt.Modules.Hotel.Application.AssemblyMarker).Assembly,
    //     typeof(Sgt.Modules.Hotel.Infrastructure.AssemblyMarker).Assembly,
    //     typeof(Sgt.Modules.Hotel.Api.AssemblyMarker).Assembly),
    public static readonly IReadOnlyList<ModuleAssemblies> All =
    [
        new("Identity",
            typeof(Sgt.Modules.Identity.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Identity.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Identity.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Identity.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Identity.Api.AssemblyMarker).Assembly),
        new("Audit",
            typeof(Sgt.Modules.Audit.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Audit.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Audit.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Audit.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Audit.Api.AssemblyMarker).Assembly),
        new("Notifications",
            typeof(Sgt.Modules.Notifications.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Notifications.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Notifications.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Notifications.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Notifications.Api.AssemblyMarker).Assembly),
        new("Configuration",
            typeof(Sgt.Modules.Configuration.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Configuration.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Configuration.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Configuration.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Configuration.Api.AssemblyMarker).Assembly),
        new("CasinoPlayer",
            typeof(Sgt.Modules.CasinoPlayer.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.CasinoPlayer.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.CasinoPlayer.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.CasinoPlayer.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.CasinoPlayer.Api.AssemblyMarker).Assembly),
        new("Finance",
            typeof(Sgt.Modules.Finance.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Finance.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Finance.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Finance.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Finance.Api.AssemblyMarker).Assembly),
        new("GamingFloor",
            typeof(Sgt.Modules.GamingFloor.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.GamingFloor.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.GamingFloor.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.GamingFloor.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.GamingFloor.Api.AssemblyMarker).Assembly),
        new("Slot",
            typeof(Sgt.Modules.Slot.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Slot.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Slot.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Slot.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Slot.Api.AssemblyMarker).Assembly),
        new("FoodBeverage",
            typeof(Sgt.Modules.FoodBeverage.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.FoodBeverage.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.FoodBeverage.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.FoodBeverage.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.FoodBeverage.Api.AssemblyMarker).Assembly),
        new("Loyalty",
            typeof(Sgt.Modules.Loyalty.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Loyalty.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Loyalty.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Loyalty.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Loyalty.Api.AssemblyMarker).Assembly),
        new("Reporting",
            typeof(Sgt.Modules.Reporting.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Reporting.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Reporting.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Reporting.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Reporting.Api.AssemblyMarker).Assembly),
        new("Assistant",
            typeof(Sgt.Modules.Assistant.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Assistant.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Assistant.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Assistant.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Assistant.Api.AssemblyMarker).Assembly),
        new("Accounting",
            typeof(Sgt.Modules.Accounting.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Accounting.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Accounting.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Accounting.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Accounting.Api.AssemblyMarker).Assembly),
        new("HumanResources",
            typeof(Sgt.Modules.HumanResources.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.HumanResources.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.HumanResources.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.HumanResources.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.HumanResources.Api.AssemblyMarker).Assembly),
        new("Hotel",
            typeof(Sgt.Modules.Hotel.Contracts.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Hotel.Domain.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Hotel.Application.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Hotel.Infrastructure.AssemblyMarker).Assembly,
            typeof(Sgt.Modules.Hotel.Api.AssemblyMarker).Assembly),
    ];
}
