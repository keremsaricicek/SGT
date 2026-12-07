# Spec 079: Dealer rotasyonu ve oyuncu konum uçları

Modül: GamingFloor · Ekranlar: `live.dealer_rotation` (assign, end; view), `player.locator` (view, mevcut) · Yapım listesi #39

## Kabul kriterleri
- KK1 Atama: masaya dealer (personel kimliği Guid + kısa kod 1–20) başlangıç zamanıyla atanır; AssignmentId idempotency. Masadaki mevcut atama ve dealer'ın başka masadaki açık ataması otomatik kapanır (aynı anda tek masa, masada tek dealer). Pasif masa reddedilir.
- KK2 Bitirme: açık atama bitirilir; zaten bitmişse etkisiz.
- KK3 Sorgu: masa bazlı açık atamalar ve aralıklı geçmiş (SQL'de süzgeç, Take).
- KK4 Konum: `GET /floor/locations` oyuncu → masa kodu, koltuk, başlangıç (açık rating'ler; kişisel veri yok).
- KK5 Her adım AuditContext + `FloorChange` olayı; tenant kapsamı.
## Uçlar
`POST /api/v1/floor/dealer-assignments` · `POST .../{id}/end` · `GET /dealer-assignments?tableId&openOnly&from&to` · `GET /locations`
