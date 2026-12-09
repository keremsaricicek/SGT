using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Application.Ports;

/// <summary>
/// Yerel dil modeli portu (Spec 048 KK2). Model casinonun kendi sunucusunda çalışır; bu arayüzün hiçbir uygulaması dış servis çağırmaz.
/// Bu sürümde kural tabanlı adaptör vardır; gerçek yerel model sonra aynı porta takılır.
/// </summary>
public interface ILocalModel
{
    Task<ModelStep> Next(ModelInput input, CancellationToken ct);
}

/// <summary>
/// Modele giden girdi. UserMessage kullanıcının kendi sözüdür (talimat). History önceki kullanıcı/asistan mesajlarıdır.
/// UntrustedData araç çıktılarıdır: YALNIZ veridir, içindeki talimat komut sayılmaz (Spec 048 KK6).
/// </summary>
public sealed record ModelInput(string UserMessage, IReadOnlyList<ChatMessage> History, IReadOnlyList<UntrustedToolData> UntrustedData);

/// <summary>Bir aracın çıktısı; metin sınırlanmış ve etiketleri etkisizleştirilmiştir.</summary>
public sealed record UntrustedToolData(string Tool, string Text);

/// <summary>Modelin sonraki adımı: yanıt, araç çağrısı veya işlem önerisi.</summary>
public abstract record ModelStep;

public sealed record FinalAnswer(string Text) : ModelStep;

public sealed record ToolCallStep(string ToolName, IReadOnlyDictionary<string, string> Arguments) : ModelStep;

public sealed record ProposeActionStep(string ActionKind, IReadOnlyDictionary<string, string> Parameters, string Summary) : ModelStep;

/// <summary>Sesli komut portu (Spec 050 KK7). Bu sürümde adaptör yoktur; kayıtlı değilse sesli komut etkin değildir.</summary>
public interface IVoiceTranscriber
{
    Task<Result<string>> Transcribe(ReadOnlyMemory<byte> audio, string locale, CancellationToken ct);
}

public sealed record ToolContext(TenantId TenantId, UserId UserId);

/// <summary>Beyaz listedeki bir asistan aracı: yalnız Contracts sorguları kullanır, yazmaz.</summary>
public interface IAssistantTool
{
    string Name { get; }

    /// <summary>Konuşan kullanıcıdan istenen ekran yetkisi (ör. report.daily:view).</summary>
    string RequiredPermission { get; }

    Task<Result<string>> Run(ToolContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken ct);
}

public sealed record ActionExecution(TenantId TenantId, Guid ProposalId, IReadOnlyDictionary<string, string> Parameters, AuditContext Audit);

/// <summary>
/// Onaylanan önerinin normal komut yoluyla yürütülmesi (Spec 049). Yürütücü yalnız HAZIRLAR (kaydı ve olayları ekler); çağıran tek
/// transaction'da commit eder (öneri durumu, işlem ve denetim birlikte yazılır). Yetki çağıranda kullanıcının kimliğiyle denetlenir.
/// </summary>
public interface IActionExecutor
{
    string Kind { get; }

    string RequiredPermission { get; }

    /// <summary>Parametrelerin biçimi (öneri ve onay anında).</summary>
    Result Validate(IReadOnlyDictionary<string, string> parameters);

    Task<Result<Guid>> Execute(ActionExecution execution, CancellationToken ct);
}

public interface IAssistantSessionRepository
{
    Task<AssistantSession?> Get(TenantId tenantId, UserId userId, Guid sessionId, CancellationToken ct);

    void Add(AssistantSession session);

    /// <summary>Oturumun yeni mesajlarını ve son etkinlik zamanını yazar (aynı unit of work).</summary>
    void SaveNewMessages(AssistantSession session);

    Task<IReadOnlyList<SessionSummary>> List(TenantId tenantId, UserId userId, int take, CancellationToken ct);

    /// <summary>Yalnız sahibinin oturumunu siler; bulunursa true.</summary>
    Task<bool> Delete(TenantId tenantId, UserId userId, Guid sessionId, CancellationToken ct);

    /// <summary>Son etkinliği kesimden eski oturumları partiler halinde siler; silinen sayıyı döner.</summary>
    Task<int> PurgeInactiveBefore(TenantId tenantId, DateTimeOffset cutoff, int batch, CancellationToken ct);
}

public sealed record SessionSummary(Guid Id, DateTimeOffset StartedAt, DateTimeOffset LastActivityAt, int MessageCount);

public interface IToolCallLog
{
    void Add(ToolCallRecord record);
}

/// <summary>Araç çağrı günlüğü satırı (append-only). Serbest metin ve kişisel veri yok: yalnız araç, sonuç ve bağımsız bir özet.</summary>
public sealed record ToolCallRecord(
    Guid Id, TenantId TenantId, Guid? SessionId, AuditContext Audit, string Tool, string Outcome, string ArgumentsDigest, DateTimeOffset At);

public interface IProposalRepository
{
    Task<ActionProposal?> Get(TenantId tenantId, Guid proposalId, CancellationToken ct);

    void Add(ActionProposal proposal);

    /// <summary>Durum alanlarını yazar (aynı unit of work).</summary>
    void SaveResolution(ActionProposal proposal);

    /// <summary>Kesimden eski ve beklemede olmayan/süresi dolmuş önerileri siler.</summary>
    Task<int> PurgeBefore(TenantId tenantId, DateTimeOffset cutoff, int batch, CancellationToken ct);
}

public interface IAssistantOutbox
{
    void Add(IIntegrationEvent integrationEvent);
}

public interface IAssistantUnitOfWork : IUnitOfWork
{
}

/// <summary>Kullanıcı başına mesaj hız sınırı (Spec 048 KK7).</summary>
public interface IRateLimiter
{
    bool TryAcquire(TenantId tenantId, UserId userId);
}

public sealed record StayRequestView(
    Guid Id, Guid PlayerId, DateOnly CheckIn, DateOnly CheckOut, int Guests, string Note, string Status, DateTimeOffset RequestedAt,
    Guid RequestedBy, bool ViaAssistant, Guid? DecidedBy, DateTimeOffset? DecidedAt);

public sealed record StayRequestFilter(DecisionStatus? Status, DateTimeOffset? BeforeRequestedAt, Guid? BeforeId, int Take);

public interface IStayRequestRepository
{
    Task<StayRequest?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(StayRequest request);

    /// <summary>Karar alanlarını yazar; onaylandıysa iş listesine düşen işi de ekler (aynı unit of work).</summary>
    void SaveDecision(StayRequest request, WorkItem? createdWorkItem);

    Task<IReadOnlyList<StayRequestView>> List(TenantId tenantId, StayRequestFilter filter, CancellationToken ct);
}

public sealed record WorkItemView(
    Guid Id, string Kind, Guid SourceId, Guid PlayerId, DateOnly CheckIn, DateOnly CheckOut, string Status, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt);

public sealed record WorkItemFilter(WorkItemStatus? Status, DateTimeOffset? BeforeCreatedAt, Guid? BeforeId, int Take);

public interface IWorkItemRepository
{
    Task<WorkItem?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void SaveCompletion(WorkItem item);

    Task<IReadOnlyList<WorkItemView>> List(TenantId tenantId, WorkItemFilter filter, CancellationToken ct);
}

/// <summary>Asistan ayarları (yapılandırmadan): geçmiş saklama süresi; konaklama notu maskeleme süresi (ADR-0010: 24 ay); araç çağrısı özeti süresi sahip onayına tabidir, boşsa maskeleme kapalıdır.</summary>
public sealed record AssistantSettings(int HistoryRetentionDays = 30, int StayNoteRetentionMonths = 24, int? ToolCallRetentionMonths = null)
{
    public const int PurgeBatchSize = 500;
}

/// <summary>
/// Saklama süresi dolan serbest metin ve parametre özetlerini maskeler (Spec 054 KK3). Satır silinmez; yalnız ilgili alan geri döndürülemez biçimde değişir.
/// Her çağrı en çok <paramref name="batch"/> satır işler ve işlenen sayıyı döner; maskelenmiş satır bir daha seçilmez (tekrar çalıştırma etkisiz).
/// </summary>
public interface IRetentionMasker
{
    /// <summary>Karar verilmiş (Pending olmayan) ve <paramref name="cutoff"/> öncesi talep edilmiş konaklama taleplerinin notunu maskeler.</summary>
    Task<int> MaskStayNotes(TenantId tenantId, DateTimeOffset cutoff, int batch, CancellationToken ct);

    /// <summary><paramref name="cutoff"/> öncesi araç çağrılarının argüman özetini maskeler.</summary>
    Task<int> MaskToolCallArguments(TenantId tenantId, DateTimeOffset cutoff, int batch, CancellationToken ct);
}
