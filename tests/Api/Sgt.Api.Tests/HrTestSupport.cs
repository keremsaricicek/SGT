using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;

namespace Sgt.Api.Tests;

/// <summary>İK API testlerinin ortak yardımcıları (sentetik veri).</summary>
internal static class HrApi
{
    public static readonly string[] Staff =
    [
        "hr.employees:create", "hr.employees:edit", "hr.employees:terminate", "hr.employees:link_player", "hr.employees:assign_card",
        "hr.contracts:define", "hr.documents:upload", "hr.documents:download", "hr.documents:archive", "hr.credentials:record", "hr.credential_alerts:run",
    ];

    public static async Task<HttpClient> UserWith(ApiFactory api, params string[] permissions)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, permissions);
        return api.ClientFor(user);
    }

    public static object Contract(decimal gross = 60_000m, string currency = "TRY") =>
        new { position = "Krupiye", department = "Oyun", kind = "Permanent", startDate = (DateOnly?)null, endDate = (DateOnly?)null, currency, monthlyGross = gross };

    public static string Doc() => $"T{Random.Shared.NextInt64(10_000_000, 99_999_999)}";

    public static async Task<(Guid Id, string Number, string Document)> Hire(HttpClient client, string? doc = null, decimal gross = 60_000m, string currency = "TRY", string hireDate = "2026-01-01")
    {
        doc ??= Doc();
        var id = Guid.NewGuid();
        var response = await client.PostAsJsonAsync("/api/v1/hr/employees", new
        {
            requestId = id, firstName = "Deniz", lastName = "Örnek", birthDate = "1990-05-17", nationality = "TR", documentType = "NationalId", documentNumber = doc,
            phone = "+905550001122", hireDate, contract = Contract(gross, currency), reasonCode = "HR",
        });
        response.EnsureSuccessStatusCode();
        var hired = (await response.Content.ReadFromJsonAsync<Hired>())!;
        return (hired.EmployeeId, hired.EmployeeNumber, doc);
    }

    public static async Task<object?> Scalar(ApiFactory api, string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    public static async Task<Exception?> Exec(ApiFactory api, string sql)
    {
        try
        {
            await using var connection = new NpgsqlConnection(api.ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();
            return null;
        }
        catch (PostgresException e)
        {
            return e;
        }
    }

    public sealed record Hired(Guid EmployeeId, string EmployeeNumber);

    public sealed record IdResponse(Guid Id);
}
