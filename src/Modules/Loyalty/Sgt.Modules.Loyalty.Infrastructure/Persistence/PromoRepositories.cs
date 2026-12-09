using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Infrastructure.Persistence;

internal sealed class LoyaltyOutbox(TrackedLoyalty tracked) : ILoyaltyOutbox
{
    public void Add(IIntegrationEvent integrationEvent) => tracked.ExtraEvents.Add(integrationEvent);
}

/// <summary>12 karakter; 0/O/1/I/L gibi karışan karakterler yok (32 harflik alfabe, ~60 bit).</summary>
internal sealed class CouponCodeGenerator : ICouponCodeGenerator
{
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public string Next() => string.Create(12, 0, static (span, _) =>
    {
        for (var i = 0; i < span.Length; i++)
        {
            span[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }
    });
}

internal sealed class PromotionRepository(LoyaltyDbContext db, TrackedLoyalty tracked) : IPromotionRepository
{
    private readonly Dictionary<Guid, PromotionRow> _promotions = [];
    private readonly Dictionary<Guid, CouponRow> _coupons = [];

    public async Task<Promotion?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Promotions.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _promotions[row.Id] = row;
        return ToDomain(row);
    }

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => db.Promotions.AnyAsync(r => r.TenantId == tenantId.Value && r.Code == code, ct);

    public async Task<IReadOnlyList<Promotion>> List(TenantId tenantId, int take, CancellationToken ct) =>
        (await db.Promotions.AsNoTracking().Where(r => r.TenantId == tenantId.Value).OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();

    public void Add(Promotion p)
    {
        var row = new PromotionRow
        {
            TenantId = p.TenantId.Value, Id = p.Id, Code = p.Code, Name = p.Name, Currency = p.Value.Currency, Amount = p.Value.Amount, ValidUntil = p.ValidUntil,
            TotalLimit = p.TotalLimit, PerPlayerLimit = p.PerPlayerLimit, CreatedAt = p.CreatedAt, DefinedBy = p.Approval.RequestedBy.Value,
        };
        Copy(p, row);
        db.Promotions.Add(row);
        _promotions[p.Id] = row;
    }

    public void Update(Promotion promotion)
    {
        if (_promotions.TryGetValue(promotion.Id, out var row))
        {
            Copy(promotion, row);
        }
    }

    public async Task<Coupon?> GetCoupon(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Coupons.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        return Track(row);
    }

    public async Task<Coupon?> GetCouponByCode(TenantId tenantId, string normalizedCode, CancellationToken ct) =>
        Track(await db.Coupons.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Code == normalizedCode, ct));

    public Task<bool> CouponCodeExists(TenantId tenantId, string normalizedCode, CancellationToken ct) =>
        db.Coupons.AnyAsync(r => r.TenantId == tenantId.Value && r.Code == normalizedCode, ct);

    public Task<int> ActiveCouponCount(TenantId tenantId, Guid promotionId, Guid playerId, CancellationToken ct) =>
        db.Coupons.CountAsync(r => r.TenantId == tenantId.Value && r.PromotionId == promotionId && r.PlayerId == playerId && r.Status != "Voided", ct);

    public async Task<decimal> IssuedTotalTry(TenantId tenantId, Guid? playerId, Guid? issuedBy, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        await db.Coupons.Where(r => r.TenantId == tenantId.Value && r.Status != "Voided" && r.IssuedAt >= from && r.IssuedAt < to
            && (playerId == null || r.PlayerId == playerId) && (issuedBy == null || r.IssuedBy == issuedBy)).SumAsync(r => (decimal?)r.TryAmount, ct) ?? 0m;

    public async Task LockPlayerDay(TenantId tenantId, Guid playerId, BusinessDay day, CancellationToken ct)
    {
        tracked.Transaction ??= await db.Database.BeginTransactionAsync(ct);
        var key = $"loyalty.coupon-player:{tenantId.Value:N}:{playerId:N}:{day.Date:yyyyMMdd}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    public void AddCoupon(Coupon c)
    {
        var row = new CouponRow
        {
            TenantId = c.TenantId.Value, Id = c.Id, PromotionId = c.PromotionId, PlayerId = c.PlayerId, Code = c.Code, Currency = c.Value.Currency, Amount = c.Value.Amount,
            TryRate = c.TryRate, TryAmount = c.TryAmount, ExpiresAt = c.ExpiresAt, NeedsApproval = c.Approval is not null, IssuedBy = c.IssuedBy.Value, IssuedAt = c.IssuedAt,
        };
        CopyCoupon(c, row);
        db.Coupons.Add(row);
        _coupons[c.Id] = row;
    }

    public void UpdateCoupon(Coupon coupon)
    {
        if (_coupons.TryGetValue(coupon.Id, out var row))
        {
            CopyCoupon(coupon, row);
        }
    }

    public async Task<IReadOnlyList<Coupon>> ListCoupons(TenantId tenantId, Guid? playerId, CouponStatus? status, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var q = db.Coupons.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (playerId is { } p)
        {
            q = q.Where(r => r.PlayerId == p);
        }

        if (status is { } s)
        {
            var name = s.ToString();
            q = q.Where(r => r.Status == name);
        }

        if (beforeAt is { } at && beforeId is { } id)
        {
            q = q.Where(r => r.IssuedAt < at || (r.IssuedAt == at && r.Id.CompareTo(id) < 0));
        }

        return (await q.OrderByDescending(r => r.IssuedAt).ThenByDescending(r => r.Id).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private Coupon? Track(CouponRow? row)
    {
        if (row is null)
        {
            return null;
        }

        _coupons[row.Id] = row;
        return ToDomain(row);
    }

    private static void Copy(Promotion p, PromotionRow r)
    {
        r.IssuedCount = p.IssuedCount;
        r.IsActive = p.IsActive;
        r.ApprovalStatus = p.Approval.Status.ToString();
        r.ApprovalDecidedBy = p.Approval.DecidedBy?.Value;
        r.ApprovalDecidedAt = p.Approval.DecidedAt;
    }

    private static void CopyCoupon(Coupon c, CouponRow r)
    {
        r.Status = c.Status.ToString();
        r.ApprovalDecidedBy = c.Approval?.DecidedBy?.Value;
        r.ApprovalDecidedAt = c.Approval?.DecidedAt;
        r.RedeemRequestId = c.RedeemRequestId;
        r.RedeemedAt = c.RedeemedAt;
        r.RedeemedBy = c.RedeemedBy?.Value;
        r.VoidReason = c.VoidReason;
    }

    private static Promotion ToDomain(PromotionRow r) => Promotion.Restore(
        r.Id, new TenantId(r.TenantId), r.Code, r.Name, Money.Of(r.Amount, r.Currency), r.ValidUntil, r.TotalLimit, r.PerPlayerLimit, r.IssuedCount, r.IsActive, r.CreatedAt,
        FourEyesDecision.Restore(new UserId(r.DefinedBy), Enum.Parse<DecisionStatus>(r.ApprovalStatus), r.ApprovalDecidedBy is { } d ? new UserId(d) : null, r.ApprovalDecidedAt));

    private static Coupon ToDomain(CouponRow r)
    {
        var status = Enum.Parse<CouponStatus>(r.Status);
        FourEyesDecision? approval = null;
        if (r.NeedsApproval)
        {
            var decision = r.ApprovalDecidedBy is null ? DecisionStatus.Pending : (status == CouponStatus.Voided && r.VoidReason == "REJECTED" ? DecisionStatus.Rejected : DecisionStatus.Approved);
            approval = FourEyesDecision.Restore(new UserId(r.IssuedBy), decision, r.ApprovalDecidedBy is { } d ? new UserId(d) : null, r.ApprovalDecidedAt);
        }

        return Coupon.Restore(
            r.Id, new TenantId(r.TenantId), r.PromotionId, r.PlayerId, r.Code, Money.Of(r.Amount, r.Currency), r.TryRate, r.TryAmount, r.ExpiresAt, status, approval,
            new UserId(r.IssuedBy), r.IssuedAt, r.RedeemRequestId, r.RedeemedAt, r.RedeemedBy is { } by ? new UserId(by) : null, r.VoidReason);
    }
}

internal sealed class TournamentRepository(LoyaltyDbContext db) : ITournamentRepository
{
    private readonly Dictionary<Guid, TournamentRow> _rows = [];
    private readonly Dictionary<Guid, TournamentEntryRow> _entries = [];

    public async Task<Tournament?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Tournaments.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _rows[row.Id] = row;
        var entries = await db.TournamentEntries.Where(e => e.TenantId == tenantId.Value && e.TournamentId == id).OrderBy(e => e.RegisteredAt).ToListAsync(ct);
        foreach (var e in entries)
        {
            _entries[e.RegistrationId] = e;
        }

        var prizes = await db.TournamentPrizes.AsNoTracking().Where(p => p.TenantId == tenantId.Value && p.TournamentId == id).OrderBy(p => p.Place).ToListAsync(ct);
        return ToDomain(row, entries, prizes);
    }

    public async Task<IReadOnlyList<Tournament>> List(TenantId tenantId, TournamentStatus? status, int take, CancellationToken ct)
    {
        var q = db.Tournaments.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (status is { } s)
        {
            var name = s.ToString();
            q = q.Where(r => r.Status == name);
        }

        var rows = await q.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Take(take).ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();
        var entries = await db.TournamentEntries.AsNoTracking().Where(e => e.TenantId == tenantId.Value && ids.Contains(e.TournamentId)).ToListAsync(ct);
        return rows.Select(r => ToDomain(r, entries.Where(e => e.TournamentId == r.Id).ToList(), [])).ToList();
    }

    public void Add(Tournament t)
    {
        var row = new TournamentRow
        {
            TenantId = t.TenantId.Value, Id = t.Id, Name = t.Name, Currency = t.EntryFee.Currency, EntryFee = t.EntryFee.Amount, MaxPlayers = t.MaxPlayers,
            PrizePercents = t.PrizePercents.ToArray(), CreatedAt = t.CreatedAt,
        };
        CopyState(t, row);
        db.Tournaments.Add(row);
        _rows[t.Id] = row;
    }

    public void Update(Tournament t)
    {
        if (!_rows.TryGetValue(t.Id, out var row))
        {
            return;
        }

        CopyState(t, row);
        foreach (var e in t.Entries)
        {
            if (_entries.TryGetValue(e.RegistrationId, out var er))
            {
                er.WithdrawnAt = e.WithdrawnAt;
                er.Score = e.Score;
            }
            else
            {
                var added = new TournamentEntryRow
                {
                    TenantId = t.TenantId.Value, RegistrationId = e.RegistrationId, TournamentId = t.Id, PlayerId = e.PlayerId, RegisteredAt = e.RegisteredAt,
                    WithdrawnAt = e.WithdrawnAt, Score = e.Score,
                };
                db.TournamentEntries.Add(added);
                _entries[e.RegistrationId] = added;
            }
        }

        var existingPlaces = db.TournamentPrizes.Local.Where(p => p.TournamentId == t.Id).Select(p => p.Place).ToHashSet();
        foreach (var p in t.Prizes.Where(p => !existingPlaces.Contains(p.Place)))
        {
            db.TournamentPrizes.Add(new TournamentPrizeRow { TenantId = t.TenantId.Value, TournamentId = t.Id, Place = p.Place, PlayerId = p.PlayerId, Amount = p.Amount });
        }
    }

    private static void CopyState(Tournament t, TournamentRow r)
    {
        r.Status = t.Status.ToString();
        r.FinishRequestedBy = t.Finish?.RequestedBy.Value;
        r.FinishDecidedBy = t.Finish?.DecidedBy?.Value;
        r.FinishDecidedAt = t.Finish?.DecidedAt;
        r.Revision++;
    }

    private static Tournament ToDomain(TournamentRow r, IEnumerable<TournamentEntryRow> entries, IEnumerable<TournamentPrizeRow> prizes)
    {
        var status = Enum.Parse<TournamentStatus>(r.Status);
        FourEyesDecision? finish = r.FinishRequestedBy is { } by
            ? FourEyesDecision.Restore(new UserId(by), r.FinishDecidedBy is null ? DecisionStatus.Pending : DecisionStatus.Approved, r.FinishDecidedBy is { } d ? new UserId(d) : null, r.FinishDecidedAt)
            : null;
        return Tournament.Restore(
            r.Id, new TenantId(r.TenantId), r.Name, Money.Of(r.EntryFee, r.Currency), r.MaxPlayers, r.PrizePercents, status, finish,
            entries.Select(e => new TournamentEntry(e.RegistrationId, e.PlayerId, e.RegisteredAt, e.WithdrawnAt, e.Score)),
            prizes.Select(p => new TournamentPrize(p.Place, p.PlayerId, p.Amount)), r.CreatedAt);
    }
}
