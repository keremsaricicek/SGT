using Microsoft.AspNetCore.Http;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Api;

internal static class ApiSupport
{
    public static async Task<IResult> WithReason(string? reason, IRequestContext request, Func<AuditContext, Task<IResult>> action)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(action);
        var code = ReasonCode.Create(reason);
        return code.IsFailure ? ResultHttpExtensions.Problem(code.Error) : await action(request.Audit(code.Value));
    }

    /// <summary>Enum adı (büyük/küçük harf duyarsız); tanımsız değer ve sayısal dizgi geçersizdir.</summary>
    public static bool TryEnum<T>(string? text, out T value)
        where T : struct, Enum
    {
        value = default;
        return text is not null && !int.TryParse(text, out _) && Enum.TryParse(text, true, out value) && Enum.IsDefined(value);
    }

    public static byte[]? DecodeBase64(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var buffer = new byte[text.Length * 3 / 4 + 3];
        return Convert.TryFromBase64String(text, buffer, out var written) ? buffer.AsSpan(0, written).ToArray() : null;
    }

    public static IResult Invalid(string field) => ResultHttpExtensions.Problem(new Error("Hr.InvalidValue", $"{field} geçersiz."));

    public static IResult Created(Guid id, string path) => Results.Created($"/api/v1/hr/{path}/{id}", new CreatedId(id));

    public static Error InvalidBase64 => HrErrors.InvalidBase64;
}
