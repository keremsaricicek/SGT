using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Integration;

public sealed record DefineVendorMappingCommand(TenantId TenantId, string Source, string VendorMachineId, string AssetNumber, AuditContext Audit);

/// <summary>Kaynak makine kodu → varlık numarası eşlemesi (vendor→kanonik). Her ekleme/değişiklik denetime düşer (eski → yeni).</summary>
public sealed class DefineVendorMappingHandler(IVendorMapRepository maps, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock) : ICommandHandler<DefineVendorMappingCommand>
{
    public async Task<Result> Handle(DefineVendorMappingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var source = (command.Source ?? string.Empty).Trim();
        var vendor = (command.VendorMachineId ?? string.Empty).Trim();
        var asset = (command.AssetNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (source.Length is < 1 or > 30 || vendor.Length is < 1 or > 60 || asset.Length is < 1 or > 30 || !asset.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            return SlotErrors.InvalidVendorMapping;
        }

        var existing = await maps.Get(command.TenantId, source, vendor, ct);
        if (existing?.AssetNumber == asset)
        {
            return Result.Success();
        }

        var now = clock.UtcNow;
        maps.Upsert(new VendorMachineMap(command.TenantId, source, vendor, asset, command.Audit, now), existing is not null);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "VendorMappingDefined", $"{source}:{vendor} {existing?.AssetNumber ?? "-"} -> {asset}", now));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListVendorMappingsQuery(TenantId TenantId, string Source, int Take = 200);

public sealed record VendorMappingView(string Source, string VendorMachineId, string AssetNumber, DateTimeOffset MappedAt);

public sealed class ListVendorMappingsHandler(IVendorMapRepository maps) : IQueryHandler<ListVendorMappingsQuery, IReadOnlyList<VendorMappingView>>
{
    public async Task<IReadOnlyList<VendorMappingView>> Handle(ListVendorMappingsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await maps.List(query.TenantId, (query.Source ?? string.Empty).Trim(), Math.Clamp(query.Take, 1, 500), ct))
            .Select(m => new VendorMappingView(m.Source, m.VendorMachineId, m.AssetNumber, m.MappedAt)).ToList();
    }
}

public sealed record IngestFeedCommand(TenantId TenantId, string Source, string Content, AuditContext Audit);

public sealed record IngestReport(int Accepted, int Duplicates, int Unmapped, int Invalid);

/// <summary>
/// Kaynak verisini <c>SlotMetersReportedV1</c> olarak yayımlar (tek giriş sözleşmesi). Eşlenmemiş makine ve geçersiz kayıt atlanır ve sayılır; aynı
/// (kaynak, referans) ikinci kez yayımlanmaz. Özet tek denetim kaydı yazar (okuma başına değil).
/// </summary>
public sealed class IngestFeedHandler(
    ISlotDataSourceFactory sources, IVendorMapRepository maps, ISourceIngestLog log, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<IngestFeedCommand, IngestReport>
{
    public async Task<Result<IngestReport>> Handle(IngestFeedCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var source = sources.FromContent(command.Source ?? string.Empty, command.Content ?? string.Empty);
        if (source.IsFailure)
        {
            return source.Error;
        }

        var read = await source.Value.Read(ct);
        if (read.IsFailure)
        {
            return read.Error;
        }

        var now = clock.UtcNow;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int accepted = 0, duplicates = 0, unmapped = 0, invalid = read.Value.InvalidCount;
        foreach (var r in read.Value.Readings)
        {
            var reference = $"{source.Value.Source}:{r.VendorMachineId}:{r.Sequence}";
            if (reference.Length > SlotErrors.MaxReferenceLength || MeterReadingWindow.Check(r.ReadAt, now).IsFailure)
            {
                invalid++;
                continue;
            }

            if (!seen.Add(reference) || await log.Exists(command.TenantId, source.Value.Source, reference, ct))
            {
                duplicates++;
                continue;
            }

            var map = await maps.Get(command.TenantId, source.Value.Source, r.VendorMachineId, ct);
            if (map is null)
            {
                unmapped++;
                continue;
            }

            log.Add(command.TenantId, source.Value.Source, reference, now);
            outbox.Add(new SlotMetersReportedV1(
                Guid.NewGuid(), command.Audit.CorrelationId, r.ReadAt, command.TenantId, source.Value.Source, reference, map.AssetNumber, r.ReadAt,
                r.CoinIn, r.CoinOut, r.Jackpot, r.GamesPlayed, r.IsReset, null));
            accepted++;
        }

        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "SourceIngest", $"{source.Value.Source} kabul {accepted}, yinelenen {duplicates}, eşlenmemiş {unmapped}, geçersiz {invalid}", now));
        await unitOfWork.Commit(ct);
        return new IngestReport(accepted, duplicates, unmapped, invalid);
    }
}
