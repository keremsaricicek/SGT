using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;

namespace Sgt.Modules.HumanResources.Api;

/// <summary>Reason kodlu basit gövde.</summary>
public sealed record HrReasonRequest(string ReasonCode);

public static partial class HumanResourcesEndpoints
{
    public static IEndpointRouteBuilder MapHumanResourcesEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var api = app.MapGroup("/api/v1/hr").RequireAuthorization(SgtClaims.Policy).WithTags("HumanResources");
        MapStaff(api);
        MapWorkforce(api);
        MapPayroll(api);
        MapCasino(api);
        return app;
    }
}
