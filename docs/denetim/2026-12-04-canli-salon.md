# Spec 030 canlı salon — uygulama notu (04.12.2026, dal faz0/proje-paketi)

Kapsam: Reporting (+ Identity katalog, OpenAPI, web şeması). Denetçi çalıştırılmadı (koordinatör kararı).

## Yapılan
- Uç noktalar: `GET /reports/live-floor` (report.live_floor:view), `GET /reports/management-panel` (report.daily:view),
  `GET|POST /reports/targets/proposals`, `POST .../{id}/decision` (report.targets:view|propose|approve).
- Reporting artık kendi şemasına sahip: `reporting.target_proposals` (+ outbox/inbox), migration `InitialReporting`; Program.cs ve ApiFactory migrate eder.
- `ReportCache` (bellek içi, tenant anahtarlı, TTL 10 sn canlı / 30 sn bugün / 10 dk geçmiş; kaynak hatasında son iyi veri, `isStale`).
- Olay sözleşmeleri: `PerformanceTargetChangedV1` (audit'e düşer), `ManagementAlertRaisedV1` (mobil bildirim; yayımlayan servis yok).
- Identity kataloğu: `report.live_floor`, `report.targets` (propose, approve); ekran sayısı testi 67.

## Açık bağımlılıklar (sahibe/koordinatöre)
1. Masa ve slot anlık verisi için GamingFloor Contracts sorgusu yok (canlı chip, açık masa, slot durumu). `ILiveFloorSource`
   şimdilik boş döner (`floorAvailable=false`). GamingFloor'da sorgu sözleşmesi + adaptör ayrı iş.
2. `ManagementAlertRaisedV1` yayımlayan arka plan servisi ve push gönderimi yok; panel yanıtı `alerts` üretir.
3. `target_proposals` karar alanları güncellenir; Finance'teki gibi DB tetikleyicisiyle "yalnız karar alanı" zorlaması eklenmedi (veri sağlığı denetimi için not).
4. Web: TV ekranı ve panel arayüzü yapılmadı; `schema.d.ts` yenilendi. Menü/rota için `report.live_floor`, `report.targets` ekran kodları kullanılacak.
5. Haftalık hedef: Pzt–seçilen gün toplamı; oyun günü başlangıç saati ayarı gelince BusinessDay güncellenmeli.

## Test
Reporting 18 test yeşil; Architecture 8; API 119 (Inspector testi yük altında bir kez zaman aşımı verdi, tek başına yeşil); Identity yeşil; build 0 uyarı.
