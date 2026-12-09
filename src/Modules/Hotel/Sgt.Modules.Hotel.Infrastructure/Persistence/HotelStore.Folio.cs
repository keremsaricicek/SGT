using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Contracts;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class TrackedHotel
{
    public Dictionary<Folio, FolioRow?> Folios { get; } = [];

    public Dictionary<TaxRateProposal, TaxRateProposalRow?> TaxProposals { get; } = [];
}

internal sealed class FolioRepository(HotelDbContext db, TrackedHotel tracked) : IFolioRepository
{
    public async Task<Folio?> Get(TenantId tenantId, Guid folioId, CancellationToken ct)
    {
        if (tracked.Folios.Keys.SingleOrDefault(f => f.TenantId == tenantId && f.Id == folioId) is { } known)
        {
            return known;
        }

        var row = await db.Folios.AsSplitQuery().Include(f => f.Entries).Include(f => f.Reversals).SingleOrDefaultAsync(f => f.TenantId == tenantId.Value && f.Id == folioId, ct);
        if (row is null)
        {
            return null;
        }

        var folio = ToDomain(row);
        tracked.Folios[folio] = row;
        return folio;
    }

    public void Add(Folio folio) => tracked.Folios[folio] = null;

    public async Task<IReadOnlyList<Folio>> ListByReservation(TenantId tenantId, Guid reservationId, CancellationToken ct)
    {
        var result = new List<Folio>();
        var known = tracked.Folios.Keys.Where(f => f.TenantId == tenantId && f.ReservationId == reservationId).ToList();
        result.AddRange(known);
        var ids = known.Select(f => f.Id).ToList();
        var rows = await db.Folios.AsSplitQuery().Include(f => f.Entries).Include(f => f.Reversals)
            .Where(f => f.TenantId == tenantId.Value && f.ReservationId == reservationId && !ids.Contains(f.Id)).ToListAsync(ct);
        foreach (var row in rows)
        {
            var folio = ToDomain(row);
            tracked.Folios[folio] = row;
            result.Add(folio);
        }

        return result.OrderBy(f => f.Window).ToList();
    }

    public async Task<Guid?> FolioOfSource(TenantId tenantId, Guid sourceId, CancellationToken ct) =>
        await db.FolioEntries.AsNoTracking().Where(e => e.TenantId == tenantId.Value && e.SourceId == sourceId).Select(e => (Guid?)e.FolioId).FirstOrDefaultAsync(ct);

    private static Folio ToDomain(FolioRow r) => Folio.Restore(
        r.Id, new TenantId(r.TenantId), r.Currency, Enum.Parse<FolioStatus>(r.Status), new UserId(r.OpenedBy), r.OpenedAt, r.ClosedAt, r.ClosedBy is { } by ? new UserId(by) : null,
        r.Entries.OrderBy(e => e.At).ThenBy(e => e.ReversesEntryId != null).Select(e => new FolioEntry(
            e.Id, Enum.Parse<FolioEntryKind>(e.Kind), Enum.Parse<EntryDirection>(e.Direction), Money.Of(e.Amount, r.Currency), e.TaxRatePercent, e.Description, e.NightDate, e.SourceId,
            e.ReversesEntryId, e.IsDeposit, e.OriginalCurrency is { } oc ? Money.Of(e.OriginalAmount!.Value, oc) : null, e.Rate, e.PlayerId,
            new AuditContext(new UserId(e.ActorId), e.Terminal, ReasonCode.Of(e.ReasonCode), e.CorrelationId), e.At, e.TransferredFromEntryId)),
        r.Reversals.OrderBy(x => x.RequestedAt).Select(x => FolioReversalRequest.Restore(
            x.Id, x.EntryId, x.Note, FourEyesDecision.Restore(new UserId(x.RequestedBy), Enum.Parse<DecisionStatus>(x.Status), x.DecidedBy is { } d ? new UserId(d) : null, x.DecidedAt),
            x.RequestedAt, new AuditContext(new UserId(x.RequestedBy), x.RequestTerminal, ReasonCode.Of(x.RequestReasonCode), x.RequestCorrelationId),
            x.DecidedBy is { } who && x.DecisionTerminal is { } t && x.DecisionReasonCode is { } rc && x.DecisionCorrelationId is { } cid
                ? new AuditContext(new UserId(who), t, ReasonCode.Of(rc), cid)
                : null)),
        r.ReservationId, r.Window, r.Label);
}

internal sealed class TaxSettingsRepository(HotelDbContext db, TrackedHotel tracked) : ITaxSettingsRepository
{
    public async Task<decimal> CurrentDefault(TenantId tenantId, CancellationToken ct)
    {
        var approved = nameof(DecisionStatus.Approved);
        return await db.TaxRateProposals.AsNoTracking().Where(p => p.TenantId == tenantId.Value && p.Status == approved)
            .OrderByDescending(p => p.DecidedAt).Select(p => (decimal?)p.RatePercent).FirstOrDefaultAsync(ct) ?? 0m;
    }

    public async Task<TaxRateProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct)
    {
        if (tracked.TaxProposals.Keys.SingleOrDefault(p => p.TenantId == tenantId && p.Id == proposalId) is { } known)
        {
            return known;
        }

        var row = await db.TaxRateProposals.SingleOrDefaultAsync(p => p.TenantId == tenantId.Value && p.Id == proposalId, ct);
        if (row is null)
        {
            return null;
        }

        var proposal = ToDomain(row);
        tracked.TaxProposals[proposal] = row;
        return proposal;
    }

    public void Add(TaxRateProposal proposal) => tracked.TaxProposals[proposal] = null;

    public async Task<IReadOnlyList<TaxRateProposal>> ListProposals(TenantId tenantId, DateTimeOffset? before, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.TaxRateProposals.AsNoTracking().Where(p => p.TenantId == tenantId.Value);
        if (before is { } at && beforeId is { } id)
        {
            query = query.Where(p => p.ProposedAt < at || (p.ProposedAt == at && p.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(p => p.ProposedAt).ThenByDescending(p => p.Id).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static TaxRateProposal ToDomain(TaxRateProposalRow r) => TaxRateProposal.Restore(
        r.Id, new TenantId(r.TenantId), r.RatePercent, FourEyesDecision.Restore(new UserId(r.ProposedBy), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } d ? new UserId(d) : null, r.DecidedAt),
        r.ProposedAt);
}

internal sealed partial class HotelUnitOfWork
{
    partial void SyncFoliosCore()
    {
        foreach (var (folio, existing) in tracked.Folios.ToList())
        {
            var row = existing ?? db.Folios.Add(new FolioRow
            {
                TenantId = folio.TenantId.Value, Id = folio.Id, Currency = folio.Currency, OpenedBy = folio.OpenedBy.Value, OpenedAt = folio.OpenedAt,
                ReservationId = folio.ReservationId, Window = folio.Window, Label = folio.Label,
            }).Entity;
            tracked.Folios[folio] = row;
            row.Status = folio.Status.ToString();
            row.ClosedAt = folio.ClosedAt;
            row.ClosedBy = folio.ClosedBy?.Value;
            row.DebitTotal = folio.DebitTotal;
            row.CreditTotal = folio.CreditTotal;
            if (folio.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            foreach (var e in folio.NewEntries)
            {
                row.Entries.Add(new FolioEntryRow
                {
                    TenantId = folio.TenantId.Value, Id = e.Id, FolioId = folio.Id, Kind = e.Kind.ToString(), Direction = e.Direction.ToString(), Amount = e.Amount.Amount,
                    TaxRatePercent = e.TaxRatePercent, Description = e.Description, NightDate = e.NightDate, SourceId = e.SourceId, ReversesEntryId = e.ReversesEntryId,
                    IsDeposit = e.IsDeposit, OriginalCurrency = e.Original?.Currency, OriginalAmount = e.Original?.Amount, Rate = e.Rate, PlayerId = e.PlayerId, TransferredFromEntryId = e.TransferredFromEntryId,
                    ActorId = e.Audit.Actor.Value, Terminal = e.Audit.Terminal, ReasonCode = e.Audit.Reason.Value, CorrelationId = e.Audit.CorrelationId, At = e.At,
                });
            }

            foreach (var rq in folio.Reversals)
            {
                var rr = row.Reversals.Find(x => x.Id == rq.Id);
                if (rr is null)
                {
                    row.Reversals.Add(new FolioReversalRow
                    {
                        TenantId = folio.TenantId.Value, Id = rq.Id, FolioId = folio.Id, EntryId = rq.EntryId, Note = rq.Note, Status = rq.Decision.Status.ToString(),
                        RequestedBy = rq.Decision.RequestedBy.Value, RequestedAt = rq.RequestedAt, RequestTerminal = rq.RequestAudit.Terminal,
                        RequestReasonCode = rq.RequestAudit.Reason.Value, RequestCorrelationId = rq.RequestAudit.CorrelationId,
                    });
                }
                else if (rr.Status != rq.Decision.Status.ToString())
                {
                    (rr.Status, rr.DecidedBy, rr.DecidedAt) = (rq.Decision.Status.ToString(), rq.Decision.DecidedBy?.Value, rq.Decision.DecidedAt);
                    (rr.DecisionTerminal, rr.DecisionReasonCode, rr.DecisionCorrelationId) = (rq.DecisionAudit?.Terminal, rq.DecisionAudit?.Reason.Value, rq.DecisionAudit?.CorrelationId);
                }
            }

            PublishFolio(folio);
            folio.ClearPending();
        }

        foreach (var (proposal, existing) in tracked.TaxProposals.ToList())
        {
            var first = proposal.PendingChanges.Count > 0 ? proposal.PendingChanges[0].Audit : null;
            var row = existing ?? db.TaxRateProposals.Add(new TaxRateProposalRow
            {
                TenantId = proposal.TenantId.Value, Id = proposal.Id, RatePercent = proposal.RatePercent, ProposedBy = proposal.Decision.RequestedBy.Value, ProposedAt = proposal.ProposedAt,
                ProposeTerminal = first?.Terminal ?? string.Empty, ProposeReasonCode = first?.Reason.Value ?? string.Empty, ProposeCorrelationId = first?.CorrelationId ?? Guid.Empty,
            }).Entity;
            tracked.TaxProposals[proposal] = row;
            row.Status = proposal.Decision.Status.ToString();
            row.DecidedBy = proposal.Decision.DecidedBy?.Value;
            row.DecidedAt = proposal.Decision.DecidedAt;
            (row.DecisionTerminal, row.DecisionReasonCode, row.DecisionCorrelationId) = (proposal.DecisionAudit?.Terminal, proposal.DecisionAudit?.Reason.Value, proposal.DecisionAudit?.CorrelationId);
            PublishChanges(proposal.TenantId, "Settings", proposal.Id, proposal.PendingChanges);
            proposal.ClearPendingChanges();
        }
    }

    private void PublishFolio(Folio folio)
    {
        foreach (var c in folio.PendingChanges)
        {
            var entry = folio.NewEntries.FirstOrDefault(e => e.Id == c.Id);
            var origin = entry is { IsReversal: true } ? folio.FindEntry(entry.ReversesEntryId!.Value) : entry; // ters kayıt, orijinalin depozito/kaynak bilgisini taşır
            Add(new HotelFolioChangedV1(
                c.Id, c.Audit.CorrelationId, c.At, folio.TenantId, c.Audit, folio.Id, c.Kind, entry?.Id, entry?.Kind.ToString(), folio.Currency,
                entry?.Amount.Amount ?? 0m, entry is null ? 0m : entry.Tax, entry?.PlayerId, c.Detail, origin?.IsDeposit ?? false, origin?.SourceId,
                (origin?.Original ?? origin?.Amount)?.Currency, (origin?.Original ?? origin?.Amount)?.Amount ?? 0m));
            if (entry is null || entry.IsCharge || entry.Kind is FolioEntryKind.Comp or FolioEntryKind.CityLedger)
            {
                continue;
            }

            var original = entry.Original ?? entry.Amount;
            if (entry.IsReversal)
            {
                Add(new HotelPaymentRefundedV1(
                    Guid.NewGuid(), c.Audit.CorrelationId, c.At, folio.TenantId, c.Audit, folio.Id, entry.ReversesEntryId!.Value, entry.Id, entry.Kind.ToString(),
                    original.Currency, original.Amount, folio.Currency, entry.Amount.Amount));
            }
            else
            {
                Add(new HotelPaymentReceivedV1(
                    Guid.NewGuid(), c.Audit.CorrelationId, c.At, folio.TenantId, c.Audit, folio.Id, entry.Id, entry.Kind.ToString(), original.Currency, original.Amount,
                    entry.IsDeposit, folio.Currency, entry.Amount.Amount, entry.Rate ?? 1m));
            }
        }
    }
}
