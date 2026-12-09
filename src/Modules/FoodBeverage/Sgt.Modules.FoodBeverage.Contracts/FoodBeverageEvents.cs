using Sgt.BuildingBlocks;

namespace Sgt.Modules.FoodBeverage.Contracts;

/// <summary>
/// Adisyonda adım oldu (Spec 031 KK9). Denetime düşer.
/// Change: Opened, LineAdded, VoidRequested, VoidApproved, VoidRejected, PlaceAssigned, Closed.
/// Detail kişisel veri içermez (oyuncu yalnız kimlikle anılır).
/// </summary>
public sealed record FbTabChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid TabId,
    string Change,
    string Detail) : IAuditableEvent
{
    public string Summary => $"Adisyon {TabId}: {Change} {Detail}";
}

/// <summary>Menü/ürün/yer tanımı değişti (Spec 031 KK1–KK2). Change: OutletDefined, ItemDefined, ItemPriceChanged, ItemActivated, ItemDeactivated.</summary>
public sealed record FbMenuChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid SubjectId,
    string Change,
    string Detail) : IAuditableEvent
{
    public string Summary => $"F&B menü {SubjectId}: {Change} {Detail}";
}

/// <summary>Stok hareketi veya reçete değişti (Spec 032 KK6). Change: ItemDefined, Receipt, Sale, CountAdjustment, Waste, RecipeDefined.</summary>
public sealed record FbStockChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid SubjectId,
    string Change,
    decimal Quantity,
    string Detail) : IAuditableEvent
{
    public string Summary => $"F&B stok {SubjectId}: {Change} {Quantity}";
}

/// <summary>
/// Adisyonda nakit tahsil edildi (Spec 033 KK3). Finance kasa girişi için tüketecek; Finance'te nakit kabul eden Contracts henüz yok,
/// bu yüzden yalnız yayımlanır. Vardiya/çekmece bilgisi taşımaz (Terminal ve kullanıcı Audit içindedir).
/// </summary>
public sealed record FbCashReceivedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid TabId,
    Guid PaymentId,
    string Currency,
    decimal Amount) : IAuditableEvent
{
    public string Summary => $"F&B nakit tahsilat {TabId}: {Amount} {Currency}";
}

/// <summary>Adisyon oyuncu comp'u ile ödendi (Spec 033 KK3). Loyalty tüketim izi için tüketebilir.</summary>
public sealed record FbCompRedeemedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid TabId,
    Guid PaymentId,
    Guid PlayerId,
    string Currency,
    decimal Amount) : IAuditableEvent
{
    public string Summary => $"F&B comp ödemesi {TabId}: {Amount} {Currency}";
}

/// <summary>Adisyon oda hesabına yazılacak (Spec 033 KK3). Otel folio (S Vista) tüketecek; şimdilik yalnız yayımlanır.</summary>
public sealed record FbRoomChargeRequestedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid TabId,
    Guid PaymentId,
    string RoomReference,
    string Currency,
    decimal Amount) : IAuditableEvent
{
    public string Summary => $"F&B oda hesabı {TabId}: {Amount} {Currency}";
}

/// <summary>
/// Kapalı adisyon ödemesi dört gözlü ters kayıtla düzeltildi (Spec 053 KK2). Orijinal ödemenin (PaymentId) tutarı/birimi/türüdür; muhasebe negatif gerçek yazar.
/// Method: Comp (bu sürümde yalnız comp düzeltilebilir). CorrectionId talep kimliğidir (tek seferlik).
/// </summary>
public sealed record FbPaymentCorrectedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid TabId,
    Guid PaymentId,
    Guid CorrectionId,
    string Method,
    Guid? PlayerId,
    string Currency,
    decimal Amount) : IAuditableEvent
{
    public string Summary => $"F&B ödeme düzeltmesi {TabId}: {Method} {Amount} {Currency}";
}
