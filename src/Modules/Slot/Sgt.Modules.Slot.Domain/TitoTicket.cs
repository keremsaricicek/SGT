using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

/// <summary>
/// Issued: bilet basıldı, bozdurulabilir. VoidPending: iptal isteği dört göz onayında (bozdurulamaz). Voided: iptal edildi.
/// RedeemApproval: eşik üstü bilet kasada bozdurulmak istendi, ikinci kişinin (dört göz) onayını bekler. RedeemPending: kasada bozdurma istendi, Finance nakit ödemesi bekliyor. Redeemed: kasadan nakit ödendi. RedeemedAtMachine: makineye kredi olarak girdi (nakit yok).
/// Expired: süre doldu (ödenmemiş yükümlülük kapandı).
/// </summary>
public enum TitoStatus
{
    Issued,
    VoidPending,
    Voided,
    RedeemApproval,
    RedeemPending,
    Redeemed,
    RedeemedAtMachine,
    Expired,
}

/// <summary>
/// TITO bilet yaşam döngüsü (Spec 073). Doğrulama numarası tenant'ta benzersizdir; tutar sonradan değişmez. Geçişler:
/// Issued→RedeemPending→Redeemed (kasa), Issued→RedeemedAtMachine, Issued→VoidPending→Voided|Issued (iptal dört gözlüdür, tek sefer), Issued→Expired.
/// Süre dolumu deterministiktir: <see cref="Expire"/> yalnız süresi geçmiş Issued bilete etkir; tekrar çağrı etkisizdir.
/// </summary>
public sealed class TitoTicket
{
    /// <summary>Bilet başına tutar üst sınırı (SAS bilet tavanı mertebesi); üstü basılamaz.</summary>
    public const decimal MaxAmount = 100_000m;

    /// <summary>Bu tutarın ÜSTÜNDEKİ bilet kasada nakde çevrilirken ikinci kişi onayı gerekir (ticket para biriminde; varsayılan, tesis ayarı ayrı iş).</summary>
    public const decimal ApprovalThreshold = 5_000m;
    public const int DefaultValidityDays = 30;
    public const int MaxValidityDays = 365;

    private TitoTicket(
        Guid id, TenantId tenantId, string validationNumber, string assetNumber, Money amount, DateTimeOffset issuedAt, DateTimeOffset expiresAt, AuditContext issueAudit,
        TitoStatus status, AuditContext? redeemAudit, DateTimeOffset? redeemRequestedAt, DateTimeOffset? paidAt, string? machineAsset, DateTimeOffset? machineRedeemedAt,
        string? voidNote, FourEyesDecision? voidDecision, AuditContext? voidAudit, AuditContext? voidDecisionAudit, DateTimeOffset? expiredAt,
        FourEyesDecision? redeemDecision, AuditContext? redeemDecisionAudit)
    {
        RedeemDecision = redeemDecision;
        RedeemDecisionAudit = redeemDecisionAudit;
        Id = id;
        TenantId = tenantId;
        ValidationNumber = validationNumber;
        AssetNumber = assetNumber;
        Amount = amount;
        IssuedAt = issuedAt;
        ExpiresAt = expiresAt;
        IssueAudit = issueAudit;
        Status = status;
        RedeemAudit = redeemAudit;
        RedeemRequestedAt = redeemRequestedAt;
        PaidAt = paidAt;
        MachineAsset = machineAsset;
        MachineRedeemedAt = machineRedeemedAt;
        VoidNote = voidNote;
        VoidDecision = voidDecision;
        VoidAudit = voidAudit;
        VoidDecisionAudit = voidDecisionAudit;
        ExpiredAt = expiredAt;
    }

    /// <summary>İstemci idempotency anahtarı.</summary>
    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string ValidationNumber { get; }

    public string AssetNumber { get; }

    public Money Amount { get; }

    public DateTimeOffset IssuedAt { get; }

    public DateTimeOffset ExpiresAt { get; }

    public AuditContext IssueAudit { get; }

    public TitoStatus Status { get; private set; }

    public AuditContext? RedeemAudit { get; private set; }

    public DateTimeOffset? RedeemRequestedAt { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public string? MachineAsset { get; private set; }

    public DateTimeOffset? MachineRedeemedAt { get; private set; }

    public string? VoidNote { get; private set; }

    public FourEyesDecision? VoidDecision { get; private set; }

    public AuditContext? VoidAudit { get; private set; }

    /// <summary>İptal kararının (onay/red) denetim bilgisi.</summary>
    public AuditContext? VoidDecisionAudit { get; private set; }

    public DateTimeOffset? ExpiredAt { get; private set; }

    /// <summary>Eşik üstü bozdurma için dört göz kararı (yoksa null).</summary>
    public FourEyesDecision? RedeemDecision { get; private set; }

    public AuditContext? RedeemDecisionAudit { get; private set; }

    public static string? NormalizeValidation(string? number)
    {
        var v = (number ?? string.Empty).Trim();
        return v.Length is >= 8 and <= 24 && v.All(char.IsAsciiDigit) ? v : null;
    }

    public static Result<TitoTicket> Issue(
        Guid id, TenantId tenantId, string? validationNumber, string? assetNumber, decimal amount, string? currency, DateTimeOffset issuedAt, int validityDays, AuditContext audit,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var validation = NormalizeValidation(validationNumber);
        var asset = (assetNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (id == Guid.Empty || validation is null || asset.Length is < 1 or > 30 || !asset.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            || !SupportedCurrencies.IsSupported(currency) || amount <= 0 || amount > MaxAmount || decimal.Round(amount, 2) != amount
            || validityDays is < 1 or > MaxValidityDays)
        {
            return SlotErrors.InvalidTitoTicket;
        }

        var window = MeterReadingWindow.Check(issuedAt, now);
        return window.IsFailure
            ? window.Error
            : new TitoTicket(id, tenantId, validation, asset, Money.Of(amount, currency!.Trim()), issuedAt, issuedAt.AddDays(validityDays), audit, TitoStatus.Issued,
                null, null, null, null, null, null, null, null, null, null, null, null);
    }

    public static TitoTicket Restore(
        Guid id, TenantId tenantId, string validationNumber, string assetNumber, Money amount, DateTimeOffset issuedAt, DateTimeOffset expiresAt, AuditContext issueAudit,
        TitoStatus status, AuditContext? redeemAudit, DateTimeOffset? redeemRequestedAt, DateTimeOffset? paidAt, string? machineAsset, DateTimeOffset? machineRedeemedAt,
        string? voidNote, FourEyesDecision? voidDecision, AuditContext? voidAudit, AuditContext? voidDecisionAudit, DateTimeOffset? expiredAt,
        FourEyesDecision? redeemDecision = null, AuditContext? redeemDecisionAudit = null) =>
        new(id, tenantId, validationNumber, assetNumber, amount, issuedAt, expiresAt, issueAudit, status, redeemAudit, redeemRequestedAt, paidAt, machineAsset, machineRedeemedAt,
            voidNote, voidDecision, voidAudit, voidDecisionAudit, expiredAt, redeemDecision, redeemDecisionAudit);

    public bool IsExpiredAt(DateTimeOffset now) => now >= ExpiresAt;

    /// <summary>
    /// Kasada bozdurma isteği. Bileti basan kişi bozduramaz (basan ≠ bozdurucu). Tutar <see cref="ApprovalThreshold"/> üstündeyse RedeemApproval (ikinci kişi onayı),
    /// değilse RedeemPending. Tekrar çağrı (RedeemApproval/RedeemPending) etkisiz başarı; false = yeni geçiş yok.
    /// </summary>
    public Result<bool> RequestRedeem(AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (audit.Actor == IssueAudit.Actor)
        {
            return SlotErrors.TitoSameActor;
        }

        switch (Status)
        {
            case TitoStatus.RedeemPending:
            case TitoStatus.RedeemApproval:
                return false;
            case TitoStatus.Issued when IsExpiredAt(now):
                return SlotErrors.TitoExpired;
            case TitoStatus.Issued:
                RedeemAudit = audit;
                RedeemRequestedAt = now;
                if (Amount.Amount > ApprovalThreshold)
                {
                    Status = TitoStatus.RedeemApproval;
                    RedeemDecision = FourEyesDecision.Request(audit.Actor);
                }
                else
                {
                    Status = TitoStatus.RedeemPending;
                }

                return true;
            default:
                return SlotErrors.TitoNotRedeemable;
        }
    }

    /// <summary>
    /// Eşik üstü bozdurma kararı: isteyen ve bileti basan karar veremez. Onay → RedeemPending (Finance ödemesi açılır); red → Issued (yeniden istenebilir).
    /// </summary>
    public Result DecideRedeem(AuditContext audit, bool approve, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != TitoStatus.RedeemApproval || RedeemDecision is null)
        {
            return SlotErrors.TitoNotRedeemable;
        }

        if (audit.Actor == IssueAudit.Actor)
        {
            return SlotErrors.TitoSameActor;
        }

        var decided = RedeemDecision.Decide(audit.Actor, approve, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        RedeemDecisionAudit = audit;
        Status = approve ? TitoStatus.RedeemPending : TitoStatus.Issued;
        return Result.Success();
    }

    /// <summary>Finance nakit ödemesi tamamlandı (olayla); tekrar teslimat etkisizdir.</summary>
    public Result MarkPaid(DateTimeOffset at)
    {
        if (Status == TitoStatus.Redeemed)
        {
            return Result.Success();
        }

        if (Status != TitoStatus.RedeemPending)
        {
            return SlotErrors.TitoNotRedeemable;
        }

        Status = TitoStatus.Redeemed;
        PaidAt = at;
        return Result.Success();
    }

    /// <summary>Makineye kredi olarak girdi (nakit yok). Aynı makineyle tekrar etkisiz başarı.</summary>
    public Result<bool> RedeemAtMachine(string? assetNumber, DateTimeOffset now)
    {
        var asset = (assetNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (asset.Length is < 1 or > 30 || !asset.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            return SlotErrors.InvalidAssetNumber;
        }

        if (Status == TitoStatus.RedeemedAtMachine)
        {
            return MachineAsset == asset ? false : SlotErrors.TitoNotRedeemable;
        }

        if (Status != TitoStatus.Issued)
        {
            return SlotErrors.TitoNotRedeemable;
        }

        if (IsExpiredAt(now))
        {
            return SlotErrors.TitoExpired;
        }

        Status = TitoStatus.RedeemedAtMachine;
        MachineAsset = asset;
        MachineRedeemedAt = now;
        return true;
    }

    /// <summary>İptal isteği (dört göz): bilet bozdurulamaz hâle gelir. Tek sefer; reddedilen iptal tekrar istenmez.</summary>
    public Result RequestVoid(string? note, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > SlotErrors.MaxNoteLength)
        {
            return SlotErrors.TitoVoidNoteRequired;
        }

        if (Status != TitoStatus.Issued || VoidDecision is not null || IsExpiredAt(now))
        {
            return SlotErrors.TitoNotVoidable;
        }

        Status = TitoStatus.VoidPending;
        VoidNote = note.Trim();
        VoidDecision = FourEyesDecision.Request(audit.Actor);
        VoidAudit = audit;
        return Result.Success();
    }

    /// <summary>İptal kararı: isteyen karar veremez. Onay → Voided; red → Issued (süre dolmuşsa expire işi kapatır).</summary>
    public Result DecideVoid(AuditContext audit, bool approve, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != TitoStatus.VoidPending || VoidDecision is null)
        {
            return SlotErrors.TitoNotVoidable;
        }

        var decided = VoidDecision.Decide(audit.Actor, approve, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        Status = approve ? TitoStatus.Voided : TitoStatus.Issued;
        VoidDecisionAudit = audit;
        return Result.Success();
    }

    /// <summary>Süresi geçmiş Issued bileti Expired yapar; uygun değilse false (etkisiz).</summary>
    public bool Expire(DateTimeOffset now)
    {
        if (Status != TitoStatus.Issued || !IsExpiredAt(now))
        {
            return false;
        }

        Status = TitoStatus.Expired;
        ExpiredAt = now;
        return true;
    }
}
