# Spec 075: Progressive jackpot tanımı ve seviye takibi

Modül: Slot · Ekran: `slot.progressive` (define, contribute, request_hit, approve_hit; view) · Yapım listesi #28

## Kabul kriterleri
- KK1 Tanım: kod 2–30 (A–Z, 0–9, -), ad 1–100, seviye Mini/Minor/Major/Grand, para birimi TRY/EUR/GBP/USD, başlangıç (seed) ≥ 0, katkı oranı 0–100 (en çok 4 ondalık), tavan (ops.) > seed. Kod tenant içinde benzersiz; aynı JackpotId aynı içerikle tekrar = aynı sonuç, farklıysa 409.
- KK2 Katkı: `RequestId` idempotency anahtarı; katkı = taban × oran/100, 2 ondalığa AwayFromZero. Tavan varsa bakiye tavanı aşmaz. Aynı RequestId aynı içerikle tekrar = SAKLANAN katkı döner, farklıysa 409.
- KK2b Güvenlik: elle katkı tabanı istek başına ≤ 10.000 (üstü doğrulanmış sayaç kaynağı gerektirir, ayrı iş); her katkı SlotChangedV1 denetim olayı üretir; bekleyen vuruş varken katkı donar (409); hareket anahtarı (tenant, tür, RequestId) olduğundan katkı kimliği vuruş kimliğiyle çakışmaz.
- KK3 Bakiye = hareketler toplamı. `progressive_movements` append-only (DB tetikleyicisi); bakiye satırı yalnız hareketle birlikte değişir.
- KK4 Vuruş (hit) dört göz: istek (makine varlık no) ve onay farklı kullanıcı; istek anında ödül (bakiye − seed) vuruş kaydına yazılır; onaylayan ExpectedAmount gönderir, kayıtlı/güncel tutarla uyuşmazsa 409 (AmountChanged); ödül = bakiye − seed, bakiye seed'e döner (Hit hareketi). Red = etkisiz. Pasif jackpot'ta katkı/vuruş yok.
- KK5 Her adım `SlotChangedV1` (AuditContext) + onayda `ProgressiveJackpotHitV1` (tutar, para birimi) outbox. Ödemenin kendisi mevcut handpay akışındadır.
- KK6 Tenant kapsamı; serbest metin sınırlı (not ≤ 500); DB CHECK'leri.
## Uçlar
`GET /api/v1/slot/progressives` · `POST` · `POST /{id}/contributions` · `POST /{id}/hits` · `POST /progressive-hits/{hitId}/decide` · `GET /{id}/movements`
