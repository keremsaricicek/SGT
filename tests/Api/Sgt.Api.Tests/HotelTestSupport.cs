using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;

namespace Sgt.Api.Tests;

/// <summary>Otel API testleri için ortak yardımcılar: personel, kurulum, SQL.</summary>
internal sealed class HotelTestSupport(ApiFactory api)
{
    public sealed record IdResponse(Guid Id);

    public sealed record Staff(HttpClient Desk, HttpClient Manager, HttpClient Admin, UserId DeskUser, UserId ManagerUser);

    public async Task<Staff> NewStaff(string[]? deskExtra = null, string[]? managerExtra = null)
    {
        var desk = UserId.New();
        var manager = UserId.New();
        var admin = UserId.New();
        foreach (var u in new[] { desk, manager, admin })
        {
            await api.AddUser(u);
        }

        var root = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.GrantTo(root, desk, ["hotel.reservations:create", "hotel.reservations:cancel", "hotel.reservations:assign_guest", "hotel.reservations:request", "hotel.guests:create", "hotel.frontdesk:check_in", "hotel.frontdesk:check_out", "hotel.frontdesk:no_show", .. deskExtra ?? []]);
        await TestRoles.GrantTo(root, manager, ["hotel.reservations:approve", .. managerExtra ?? []]);
        await TestRoles.GrantTo(root, admin, "hotel.room_types:define", "hotel.rooms:define");
        return new Staff(api.ClientFor(desk), api.ClientFor(manager), api.ClientFor(admin), desk, manager);
    }

    /// <summary>Bir oda tipi ve n oda tanımlar; odalar Clean yapılır (kat hizmeti API'si Spec 043'te).</summary>
    public async Task<(Guid TypeId, List<(Guid Id, string Number)> Rooms)> Inventory(HttpClient admin, int rooms, string currency = "EUR", decimal rate = 100m, decimal tax = 10m)
    {
        var typeId = Guid.NewGuid();
        var code = $"T{Guid.NewGuid():N}"[..12];
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/hotel/room-types", new { roomTypeId = typeId, code, name = "Standart", maxOccupancy = 2, currency, nightlyRate = rate, taxRatePercent = tax, reasonCode = "HOTEL" })).StatusCode);
        var list = new List<(Guid, string)>();
        for (var i = 0; i < rooms; i++)
        {
            var id = Guid.NewGuid();
            var number = $"{Guid.NewGuid():N}"[..8];
            Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/hotel/rooms", new { roomId = id, number, floor = 1, roomTypeId = typeId, reasonCode = "HOTEL" })).StatusCode);
            await Execute($"UPDATE hotel.rooms SET status = 'Clean' WHERE id = '{id}'");
            list.Add((id, number));
        }

        return (typeId, list);
    }

    public static async Task<Guid> Guest(HttpClient desk, string? document = null, string phone = "+90 555 111 22 33")
    {
        var id = Guid.NewGuid();
        var response = await desk.PostAsJsonAsync("/api/v1/hotel/guests", new
        {
            guestId = id, firstName = "Test", lastName = "Konuk", nationality = "TR", birthDate = "1985-05-05", documentType = "Passport",
            documentNumber = document ?? $"P{Guid.NewGuid():N}"[..9], phone, reasonCode = "HOTEL",
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return id;
    }

    public static string Day(int offset) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, BusinessCalendar.TimeZone).DateTime).AddDays(offset).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public static async Task<HttpResponseMessage> Reserve(HttpClient desk, Guid typeId, Guid reservationId, int fromOffset, int nights, Guid? guest = null) =>
        await desk.PostAsJsonAsync("/api/v1/hotel/reservations", new
        {
            reservationId, roomTypeId = typeId, arrival = Day(fromOffset), departure = Day(fromOffset + nights), adults = 1, guestId = guest, reasonCode = "HOTEL",
        });

    public async Task<long> Count(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<string?> Text(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (await command.ExecuteScalarAsync())?.ToString();
    }

    public async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task AssertRejected(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }
}
