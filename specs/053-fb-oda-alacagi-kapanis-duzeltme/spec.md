# Spec 053: F&B reddedilen oda kalemi alacağı ve kapalı adisyon düzeltmesi

Modül: FoodBeverage · Ürün: S Plus · Ekranlar: fb.tabs

## Kabul kriterleri
- KK1: Oda hesabına yazılması otel tarafından reddedilen (eşleşmeyen) F&B kalemi için F&B tarafında "Reddedildi" durumu ve alacak kapanışı olur: oda hesabı alacağı ters kayıtla kapanır, adisyon düzeltme gerektirir listesine düşer. Fark listesi boştur (her oda kalemi ya kabul ya kapanmış).
- KK2: Kapalı adisyon düzeltmesi yalnız ters kayıtla: dört gözlü talep (RequestId idempotent, gerekçe), onayda orijinale bağlı tek seferlik ters kayıt (tutar, ödeme türü aynı); kapalı adisyon UPDATE edilmez.
- KK3: Olaylar `AuditContext` taşır; ters kayıt `FbCashReceivedV1`/`FbRoomChargeRequestedV1` işaretli tutar veya ayrı düzeltme olayıyla muhasebeye gider.
