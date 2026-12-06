# 2026-12-06 · T0 · 055 iskelet ve 056 demo

## 055 `build/new-slice.sh` (tamam)
- `build/new-slice.sh <Modül> <Özellik> <Ad>`: komut, doğrulayıcı (statik), handler, endpoint, test üretir; `<Modül>Endpoints.cs` ve `<Modül>InfrastructureModule.cs` içine tek satır ekler.
- Geçici dilim (Finance/Cage/ProbeSlice) ile doğrulandı: Api ve Infrastructure 0 hata, dilim testleri 4/4 geçti; geçici dosyalar silindi.
- CLAUDE.md Komutlar bölümüne satır eklendi. Commit `a40eaab`, push edildi.

## 056 demo
**Tohum (Sgt.DemoData, Sgt.DemoData.Tests 39/39):**
- Yeni: `OperationsSetupSeeder` (sıra 58; F&B menüsü, oda tipleri/odalar, personel kurulumda), `HotelDesk`, `StaffDesk`, `WeekRecords` (son 7 gün: F&B iki adisyon, bir oda temizliği, sekiz personelden altısının vardiyası).
- Değişen: `DaySimulator` (gün planına WeekRecords eklendi; önceki gün arka plan boşaltması bitmeden yeni gün başlamaz), `LiveFloor` (bugünün açık vardiyası müdürün; çip satışı müdür adına), `CageDesk` (`OpenShiftAs`, `SellChips` actor parametresi), `HotelSeeder`, `HumanResourcesSeeder`, `FoodBeverageSeeder` (yalnız tanım çağrıları kurulum adımına taşındı; muhasebe/F&B modül kodu dokunulmadı).
- Doğrulama: `WeekRecordsTests` 5 test. Tam tohum (Showcase) temiz veritabanında 36,7 sn'de tamamlandı; 7 günde F&B 2/gün, vardiya 6/gün, temizlik 7 oda (2 oda kirli).

**Playwright senaryosu (`clients/web/scripts/demo-scenario.mjs`, 42/42 kontrol):**
- Yazma: buy-in 5.000 TRY (müdür), comp talebi 2.500 TRY (host) + müdür onayı, folio tahsilatı 200 TRY (müdür).
- Okuma kontrolleri koyu ve açık temada; görüntü 6 (`docs/denetim/2026-12-06-demo/`).
- Web: lint, typecheck, test (203/203) geçti; build önceki derlemede geçti (web kaynağı değişmedi).

**Açık / sınırlar:**
- Tam `dotnet build Sgt.slnx` bellek sınırında (OOM) tamamlanamadı; yalnız Sgt.Api ve Sgt.DemoData derlendi (0 hata).
- Yazma adımları her çalıştırmada yeni kayıt ekler (idempotent değil).
- Kasiyer rolü hesap ekranına erişemez; buy-in bu yüzden müdür üzerinden yapılıyor. Rol kararı sahibe ait.
- Paylaşılan çalışma ağacında başka ajanın işi var; 052 commit'i (`549be9f`) yanlışlıkla bu kodun bir kısmını içeriyor (DemoData dosyaları). Geçmiş yeniden yazılmadı.
