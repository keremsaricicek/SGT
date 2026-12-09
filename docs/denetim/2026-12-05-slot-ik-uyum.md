# Slot düzeltme şeması + İK çalışan seçimi (2026-12-05, faz0/proje-paketi)

## 1. Slot /slot/adjustments şeması
- Kök neden: Finance ve Slot'ta aynı adlı `AdjustmentRequest` kaydı vardı; OpenAPI şema adı çakıştı, Finance'inki (`transactionId, note, reasonCode`) yayımlandı.
- Düzeltme: Slot kaydı `SlotAdjustmentRequest` oldu (önce başarısız test: `SlotApiTests.OpenApi_adjustment_schema_matches_slot_request_body`). OpenAPI ve web tipleri yeniden üretildi.
- Web: sayaç girişi ekranında "Düzeltme" düğmesi (`slot.meters:adjust`) ve pencere: makine seçimi, iş günü, eksi/artı farklar, zorunlu not, idempotency anahtarı. Hepsi sıfır fark istemcide engellenir. Kurallar: `slotRules.ts` (`parseMeterDelta`, `parseGamesDelta`, `hasNonZeroDelta`).

## 2. İK çalışan arama
- Sunucu: `GET /api/v1/hr/employees/lookup?q&cursor&limit`; `hr.employees:view`; tenant kapsamlı; yalnız aktif personel; ad/soyad ya da sicil başlangıcı; sayfalı; yalnız `id, number, firstName, lastName` döner. (Not: ayrı ekran kodu açılmadı; izin mevcut `hr.employees:view`.)
- Web: `EmployeePicker` (arama kutusu + seçim listesi, kimlik gösterilmez). İzin, vardiya, fazla mesai, avans/kesinti, performans/disiplin, yasak ve bahşiş havuzu formlarındaki elle kimlik girişi kaldırıldı; tablolarda `kimlik.slice(0,8)` yerine "sicil · ad soyad" (aktif personel dizini, en çok 200).

## Doğrulanmayanlar
- Playwright ekran görüntüsü (koyu/açık) alınmadı; bileşenler mevcut ortak form/stil sınıflarını kullanır.
- Tablolarda ayrılmış personelin adı dizinde olmadığı için "—" görünür.
- `requestedBy` (kullanıcı kimliği) sütunları bu işin dışında kaldı.
