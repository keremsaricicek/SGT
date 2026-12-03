# GamingFloor: Spec 027-029 (inspector el sonu, canlı chip takibi, RFID) — 2026-12-03

Test: GamingFloor 35, API 110, Architecture 8, Identity 45 + 7 yeşil; build uyarısız; OpenAPI + web tipleri güncel.

## Yapılan
- 027: `CasinoTerminal` (kayıtlı cihaz), `ChipEntry` (append-only), `Rating.RecordHand/AdjustChips/FinishFromHands`. Ortalama bahis = toplam bahis / el; süre başlangıç–bitiş.
  Idempotency: `chip_entries` PK `(tenant_id, request_id)`, aynı içerik saklanan sonucu döner, farklı içerik 409. Olay: `PlayerChipsChangedV1` (AuditContext, Kind = Hand|Adjustment; Finance yalnız Hand'den türetir).
- Cihaz güvenliği (güvenlik taraması bulgusu): `X-Terminal` serbest metin, taklit edilebilir. Sunucu üretimli 256 bit cihaz sırrı, yalnız SHA-256 özeti saklanır, kayıt/döndürmede tek seferlik gösterilir; istemci `X-Terminal-Key` gönderir; `DeviceGate` sabit zamanlı karşılaştırır. Başarısız deneme `DeviceRejected` olarak denetime (sırsız). `live.devices:rotate` yetkisi. Sonraki komutlar `DeviceGate` kullanmalı.
- 028: masa açılış stoğu (`table_sessions.opening_stock`), `GET /floor/tables/{id}/chips` (koltuk, önündeki chip, oynanan miktar, göstergesel masa sonucu). Masa stoğu eksiye düşmeme kuralı Finance'te (015-018 düzeltme raporu madde 2); GamingFloor uygulamaz.
- 029: `IRfidReader`/`IRfidWriter` portları, `UnconfiguredRfidDevice` (varsayılan), `SimulatedRfidDevice` (test/demo), `POST /floor/ratings/seat-by-card`.
- Migration'lar `InspectorHands`, `TerminalDeviceKey` (CHECK, FK, append-only + kiracı tetikleyicisi; Down kayıt varsa durur; Up→Down→Up testli). Identity: `live.hands`, `live.chip_tracking`, `live.devices`; web i18n.

## Açık / koordinatöre
1. RFID kart → oyuncu eşlemesi için CasinoPlayer.Contracts'a `IPlayerCardQuery` gerekir (kapsam dışı olduğundan eklenmedi); GamingFloor'da `IPlayerCardResolver` portu ve "tanımsız" varsayılan var. Sözleşme gelince adaptör bağlanır.
2. Finance: `PlayerChipsChangedV1` (Kind = Hand) tüketicisi ile HandResult işlemi yazılmalı (RequestId idempotency anahtarı). GamingFloor Finance'e dokunmadı.
3. Cihaz sırrı için başarısız deneme hız sınırı yok (256 bit sır; not edildi).
4. `ScreenCatalogTests` ekran sayısı 62 (başka koldan eklenenler dahil).
