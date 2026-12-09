using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Contracts;

/// <summary>
/// Otel tanımı/kat hizmetleri/hizmet rezervasyonu adımı (Spec 041, 043). Denetime düşer. Subject: RoomType, Room, Guest, Settings, Housekeeping, Maintenance, ServiceResource, ServiceBooking.
/// Detail kişisel veri içermez (misafir yalnız kimlikle anılır).
/// </summary>
public sealed record HotelChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    string Subject,
    Guid SubjectId,
    string Change,
    string Detail) : IAuditableEvent
{
    public string Summary => $"Otel {Subject} {SubjectId}: {Change} {Detail}".TrimEnd();
}

/// <summary>
/// Rezervasyon/konaklama adımı (Spec 041, 044). Change: Created, Requested, Approved, Rejected, GuestAssigned, Cancelled, NoShow, CheckedIn, CheckedOut.
/// PlayerId bağlı casino oyuncusudur (kişisel veri değil, kimlik).
/// </summary>
public sealed record HotelReservationChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid ReservationId,
    string Change,
    string Status,
    string Source,
    Guid? PlayerId,
    Guid? GuestId,
    DateOnly Arrival,
    DateOnly Departure,
    string Detail) : IAuditableEvent
{
    public string Summary => $"Rezervasyon {ReservationId}: {Change} {Detail}".TrimEnd();
}

/// <summary>
/// Folio adımı (Spec 042). Change: Opened, ChargePosted, DepositTaken, PaymentTaken, ChargeReversed, PaymentReversed, ReversalRequested, ReversalApproved, ReversalRejected, Closed.
/// Tutarlar folio para biriminde; Amount/TaxAmount satır yoksa 0. Muhasebe tüketicisi için gelir/vergi bilgisi taşır.
/// IsDeposit ve SourceId sonradan eklenen isteğe bağlı alanlardır (geriye uyumlu; eski olaylarda false/null): ters kayıtta ORİJİNAL kalemin değerlerini taşır.
/// SourceCurrency/SourceAmount: kalemin folio'ya çevrilmeden önceki ORİJİNAL birimi/tutarı (kur çevrimi olduysa; yoksa folio değeri). Ters kayıtta orijinal kalemin değerini taşır; F&amp;B tanımasının aynı tutar/birimle kapanması için.
/// IsDeposit: kalem/ters kayıt depozitodur. SourceId: kalem harici bir satıştan (F&amp;B ödeme kimliği, hizmet) geldi; yoksa elle girilmiştir.
/// </summary>
public sealed record HotelFolioChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid FolioId,
    string Change,
    Guid? EntryId,
    string? EntryKind,
    string Currency,
    decimal Amount,
    decimal TaxAmount,
    Guid? PlayerId,
    string Detail,
    bool IsDeposit = false,
    Guid? SourceId = null,
    string? SourceCurrency = null,
    decimal SourceAmount = 0m) : IAuditableEvent
{
    public string Summary => $"Folio {FolioId}: {Change} {Detail}".TrimEnd();
}

/// <summary>
/// Folio'da ödeme alındı (Spec 042 KK9). Method: Cash, Card, BankTransfer (Comp için üretilmez). Finance/muhasebe tüketebilir; vardiya bilgisi taşımaz.
/// Currency/Amount ödemenin alındığı birimdir; FolioAmount folio birimindeki karşılığı, Rate kullanılan çapraz kurdur.
/// </summary>
public sealed record HotelPaymentReceivedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid FolioId,
    Guid PaymentId,
    string Method,
    string Currency,
    decimal Amount,
    bool IsDeposit,
    string FolioCurrency,
    decimal FolioAmount,
    decimal Rate) : IAuditableEvent
{
    public string Summary => $"Otel ödemesi {FolioId}: {Method} {Amount} {Currency}";
}

/// <summary>Alınmış ödeme dört gözlü ters kayıtla iade edildi (Spec 042 KK5). Alanlar HotelPaymentReceivedV1 ile aynı anlamdadır.</summary>
public sealed record HotelPaymentRefundedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid FolioId,
    Guid PaymentId,
    Guid ReversalId,
    string Method,
    string Currency,
    decimal Amount,
    string FolioCurrency,
    decimal FolioAmount) : IAuditableEvent
{
    public string Summary => $"Otel ödeme iadesi {FolioId}: {Method} {Amount} {Currency}";
}

/// <summary>
/// Otelin eşleşmeyen F&amp;B oda hesabı kaydını reddetmesi (Spec 053 KK1). F&amp;B adisyonu oda hesabına yazılmış sayılmış (muhasebe alacağı tanınmış) ama
/// hiçbir folio'ya yazılmadı: muhasebe alacağı kapatır. Currency/Amount orijinal F&amp;B ödemesinin birim ve tutarıdır (geçersiz kayıt için bu olay üretilmez).
/// </summary>
public sealed record FbRoomChargeRejectedV1(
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
    public string Summary => $"Reddedilen F&B oda hesabı {TabId}: {Amount} {Currency}";
}

/// <summary>
/// Cari hesap (city ledger) adımı (Spec 062). Change: Defined, Transferred (folio bakiyesi cariye aktarıldı: şirketten alacak doğar, misafir folio alacağı kapanır),
/// Settled (şirket ödedi: Method Card/BankTransfer; şirketten alacak kapanır). Tutar hesap para biriminde ve pozitiftir; Defined için 0.
/// Muhasebe tüketicisi Transferred/Settled ile yevmiye üretir. FolioId yalnız Transferred'da dolu; EntryId defter satırının kimliğidir.
/// </summary>
public sealed record HotelCityLedgerChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid AccountId,
    string Change,
    Guid? EntryId,
    Guid? FolioId,
    string? Method,
    string Currency,
    decimal Amount,
    string Detail) : IAuditableEvent
{
    public string Summary => $"Cari hesap {AccountId}: {Change} {Detail}".TrimEnd();
}

/// <summary>Fatura veya makbuz kesildi (Spec 061). Kind: Invoice, Receipt. Tutarlar brüt/vergi, belge para biriminde. Unvan kişisel veri olabileceğinden olayda taşınmaz.</summary>
public sealed record HotelInvoiceIssuedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid InvoiceId,
    string Kind,
    string Number,
    Guid FolioId,
    string Currency,
    decimal Gross,
    decimal Tax) : IAuditableEvent
{
    public string Summary => $"Otel {Kind} {Number}: {Gross} {Currency}";
}
