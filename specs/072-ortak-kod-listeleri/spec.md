# Spec 072: Ortak kod listeleri (sebep kodu, ödeme yöntemi, belge tipi, iptal nedeni, olay tipi)

Modül: Configuration · Ekran: `admin.code_lists` (define, edit, deactivate; view) · Durum: sunucu uygulandı (yapım listesi #25)

## Kabul kriterleri
- KK1 Listeler kapalı kümedir: REASON_CODE, PAYMENT_METHOD, DOCUMENT_TYPE, VOID_REASON, INCIDENT_TYPE (yeni liste = yeni sabit). Bilinmeyen liste 400.
- KK2 Tanım (`define`): kod 2–50 (A–Z, 0–9, _; büyük harfe çevrilir), TR ve EN ad 1–100, sıra 0–10000. Kod bir kez tanımlanır ve DEĞİŞMEZ.
- KK3 İdempotency: aynı (liste, kod) aynı içerikle tekrar = etkisiz başarı (ikinci denetim olayı yok); farklı içerikle 409; eşzamanlı çift tanım 409 (PK benzersizliği).
- KK4 Düzenle (`edit`): yalnız ad ve sıra; değişiklik yoksa etkisiz. Eşzamanlı düzenleme xmin ile 409.
- KK5 Pasife al / yeniden aç (`deactivate`): silme yok; zaten o durumdaysa etkisiz. Pasif kod listede `includeInactive=true` ile görünür, `ICodeListQuery.Active/IsActive` (Contracts) onu döndürmez; geçmiş kayıtlar koda bağlı kalır.
- KK6 Her değişiklik `CodeListEntryChangedV1` (AuditContext: Actor, Terminal, ReasonCode, CorrelationId) outbox ile aynı transaction'da denetime düşer.
- KK7 Tenant kapsamı: tüm sorgular ve yazmalar tenant filtreli (PK `(tenant_id, list_kind, code)`); başka tenant'ın kodu 404.
- KK8 DB: CHECK (liste adı, kod deseni, ad uzunluğu, sıra aralığı); kayıt silinmez (uygulama silme ucu yok).
## Uçlar
`GET /api/v1/configuration/code-lists` · `GET .../{list}?includeInactive=` · `POST .../{list}/entries` · `PUT .../{list}/entries/{code}` · `POST .../{list}/entries/{code}/deactivate|activate`
## Not
Adlara kişisel/sağlık verisi yazılmaz. Tesis varsayılan kayıtları (ilk kurulum seti) kapsam dışı; modüller bu listeyi `ICodeListQuery` ile okur (bağlama ayrı iş).
