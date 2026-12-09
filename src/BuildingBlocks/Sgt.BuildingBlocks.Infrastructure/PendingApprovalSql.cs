using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;

namespace Sgt.BuildingBlocks.Infrastructure;

/// <summary>
/// Bir modül tablosunun "bekleyen" tanımı. Tüm alanlar KOD SABİTİDİR (kullanıcı girdisi değil): tablo ve sütun adları SQL'e doğrudan yazılır.
/// <see cref="Where"/> bekleyen satırları seçer (ör. <c>status = 'Pending'</c>); <see cref="PathTemplate"/> içinde <c>{id}</c> yer tutucudur; karar yolu üst kaydın kimliğini de istiyorsa (ör. folio, misafir) <see cref="ExtraColumn"/> değeri <c>{extra}</c> yerine yazılır.
/// </summary>
public sealed record PendingApprovalTable(
    string Table,
    string Kind,
    string Permission,
    string PathTemplate,
    string Where = "status = 'Pending'",
    string RequesterColumn = "requested_by",
    string RequestedAtColumn = "requested_at",
    string? AmountColumn = null,
    string? CurrencyColumn = null,
    string? LabelColumn = null,
    string? ExtraColumn = null);

public sealed class PendingApprovalRow
{
    public Guid Id { get; set; }

    public Guid Requester { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public decimal? Amount { get; set; }

    public string? Currency { get; set; }

    public string? Label { get; set; }

    public string? Extra { get; set; }
}

/// <summary>
/// Modülün kendi DbContext'i üzerinden tablo listesini okuyan ortak uygulama: tenant ve imleç süzgeci SQL'de, her tablodan en çok <c>take</c> satır
/// (en eskiden), sonuç birleştirilip (RequestedAt, Id) sırasıyla <c>take</c>'e kısaltılır. Bellekte süzme yoktur.
/// </summary>
public sealed class SqlPendingApprovalSource(string module, DbContext db, IReadOnlyList<PendingApprovalTable> tables) : IPendingApprovalSource
{
    public string Module { get; } = module;

    public async Task<IReadOnlyList<PendingApproval>> List(TenantId tenantId, PendingApprovalCursor? after, int take, CancellationToken ct)
    {
        var all = new List<PendingApproval>();
        foreach (var t in tables)
        {
            var amount = t.AmountColumn is null ? "NULL::numeric" : $"\"{t.AmountColumn}\"::numeric";
            var currency = t.CurrencyColumn is null ? "NULL::text" : $"\"{t.CurrencyColumn}\"::text";
            var label = t.LabelColumn is null ? "NULL::text" : $"\"{t.LabelColumn}\"::text";
            var extra = t.ExtraColumn is null ? "NULL::text" : $"\"{t.ExtraColumn}\"::text";
            var cursor = after is null ? string.Empty : $" AND (\"{t.RequestedAtColumn}\" > @after OR (\"{t.RequestedAtColumn}\" = @after AND id > @afterId))";
            var sql = $"SELECT id AS \"id\", \"{t.RequesterColumn}\" AS \"requester\", \"{t.RequestedAtColumn}\" AS \"requested_at\", {amount} AS \"amount\", {currency} AS \"currency\", {label} AS \"label\", {extra} AS \"extra\" " +
                      $"FROM {t.Table} WHERE tenant_id = @tenant AND {t.Where}{cursor} ORDER BY \"{t.RequestedAtColumn}\", id LIMIT @take";
            var parameters = new List<NpgsqlParameter> { new("tenant", tenantId.Value), new("take", take) };
            if (after is not null)
            {
                parameters.Add(new NpgsqlParameter("after", after.RequestedAt));
                parameters.Add(new NpgsqlParameter("afterId", after.Id));
            }

            var rows = await db.Database.SqlQueryRaw<PendingApprovalRow>(sql, parameters.Cast<object>().ToArray()).ToListAsync(ct);
            all.AddRange(rows.Select(r => new PendingApproval(
                Module, t.Kind, r.Id, Summarize(t.Kind, r), r.Requester, r.RequestedAt, r.Currency?.Trim(), r.Amount, t.Permission, t.PathTemplate.Replace("{id}", r.Id.ToString(), StringComparison.Ordinal).Replace("{extra}", r.Extra ?? string.Empty, StringComparison.Ordinal))));
        }

        return all.OrderBy(a => a.RequestedAt).ThenBy(a => a.Id).Take(take).ToList();
    }

    private static string Summarize(string kind, PendingApprovalRow r) =>
        string.Join(' ', new[] { kind, r.Label, r.Amount is { } a ? a.ToString("0.##", CultureInfo.InvariantCulture) + " " + r.Currency?.Trim() : null }.Where(s => !string.IsNullOrWhiteSpace(s)));
}
