# Spec 082: Gözetim olay günlüğü ve olay raporu

Modül: Audit (yeni dilim) · Ekran: `surveillance.incidents` (open, note, close, approve_close; view) · Yapım listesi #30

## Kabul kriterleri
- KK1 Olay açma: başlık (≤200), tür, önem, yer (≤100), kamera/zaman referansı (≤100), oyuncu no (≤30, ops.), açıklama (≤2000), olay zamanı. IncidentId idempotency (aynı içerik aynı sonuç, farklı = 409).
- KK2 Kanıt notu: yalnız kapanmamış olaya, NoteId idempotency, ≤1000 karakter, silinmez/değişmez (append-only).
- KK3 Kapatma dört gözlü: kapatma isteği (çözüm metni ≤2000, en az bir not gerekir) → ClosePending; ikinci kullanıcı onaylar (Closed) veya reddeder (Open'a döner). İsteyen onaylayamaz; kapanan olaya not/istek eklenemez.
- KK4 Olay raporu: olay + notlar + zaman çizelgesi (her adım Actor/Terminal/ReasonCode/CorrelationId).
- KK5 Liste imleçli, durum/tür/tarih süzgeci SQL'de. Her adım audit girdisi yazar. Serbest metinlere kişisel/sağlık verisi yazılmaz.
## Uçlar
`POST /api/v1/audit/incidents` · `GET /incidents` · `GET /incidents/{id}` · `POST .../{id}/notes` · `POST .../{id}/close-requests` · `POST .../{id}/close-decision` · `GET .../{id}/report`
