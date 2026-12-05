# Spec 030: Canlı salon ve yönetici paneli (R2)

Modül: Reporting (+ Finance, GamingFloor, Loyalty sözleşmeleri) · Ürün: S Plus · Durum: Tamamlandı (04.12.2026)
Ekranlar: report.live_floor (büyük TV, salt okuma), report.targets (hedef/bütçe ayarı), report.daily (panel özeti)
Kaynak: docs/kararlar.md (9d.2 canlı salon ekranı; yönetici paneli: canlı salon, günlük kâr/zarar, hedef/bütçe, mobil bildirim)

## Amaç
Salon müdürü ve yönetim, TV'de ve panelde salonun anlık durumunu ve günün kâr/zarar özetini görür; hedef/bütçeyle karşılaştırır.
Reporting hiçbir modülün tablosuna erişmez (K2): veri yalnız Contracts sorgularından gelir, kendi tablosu yalnız hedeflerdir.

## Kabul kriterleri
- KK1: `GET /api/v1/reports/live-floor` (`report.live_floor:view`): açık masa sayısı, koltuk, oturan oyuncu, doluluk yüzdesi; masa başına
  oyuncu sayısı, oyuncuların önündeki toplam chip ve oynanan miktar (sayfalı: `page`, `pageSize` ≤ 100, masa koduna göre sıralı); slot durum sayıları.
- KK2: Gün içi kâr/zarar (para birimi bazında): canlı oyun casino sonucu + slot makine kazancı. Saatlik tahmin = gün başından geçen saate bölünür
  (en az 1 saat); drop tahmini = çip satışı / geçen saat. Tahminler göstergesel olarak işaretlidir.
- KK3: Kasa durumu: açık/kapanan vardiya, ters kayıt, kapanış farkı toplamı, yeniden uygulanabilir bekleyen el sonucu sayısı.
- KK4: Salon verisi (masa/slot anlık) henüz sağlayan modül yoksa `floorAvailable=false` döner, kalan bölümler yine dolar (lisanssız/eksik veri boş döner).
- KK5: Okuma tenant kapsamlıdır, kısa TTL ile (varsayılan 10 sn) önbelleklenir; yanıt `updatedAt` ve `ageSeconds` taşır. Kaynak
  geçici hata verirse son iyi veri `isStale=true` ile döner; 60 sn'den eskiyse de `isStale=true`.
- KK6: Yönetici paneli `GET /api/v1/reports/management-panel?date=` (`report.daily:view`): günlük ve haftalık (Pzt–Paz, seçilen güne kadar) gerçekleşen
  ile hedef karşılaştırması. Tarih bugünden ileri olamaz ve 92 günden eski olamaz (400).
- KK7: Hedef türleri: `WinTarget` (casino sonucu ≥ hedef) ve `LossBudget` (zarar ≤ bütçe). Dönem: Daily/Weekly; para birimi TRY/EUR/GBP/USD; tutar > 0, 2 hane.
- KK8: Hedef tanımı dört gözlüdür: `report.targets:propose` öneri verir (RequestId idempotency, gerekçe kodu), `report.targets:approve` başka bir kişi
  onaylar/reddeder; öneren onaylayamaz (403). Yürürlükteki hedef, aynı (dönem, tür, para birimi) için en son onaylanandır. Karar eşzamanlılığa karşı korunur.
- KK9: Hedef listesi: `GET /api/v1/reports/targets/proposals` imleç sayfalı (limit ≤ 100), tenant kapsamlı.
- KK10: Mobil bildirim olay sözleşmesi `ManagementAlertRaisedV1` (Reporting.Contracts): hedef tutturuldu / zarar bütçesi aşıldı. Panel yanıtı `alerts`
  listesini üretir; olayı yayımlayan ve telefona ileten servis kapsam dışıdır.
- KK11: Hedef önerisi ve kararı `PerformanceTargetChangedV1` (denetlenebilir olay) ile audit'e düşer.

- KK-V1 (veri sağlığı): Hedef önerisi DB'de CHECK (durum/dönem/tür/para birimi listeleri, tutar > 0 ve en çok 100.000.000, `decided_by <> requested_by`, karar alanı tutarlılığı),
  karar sonrası UPDATE/DELETE'e kapalı tetikleyici ve (tenant, dönem, tür, para birimi) başına tek bekleyen öneri (kısmi UNIQUE) ile korunur. İkinci bekleyen öneri `Reporting.PendingProposalExists` (409);
  üst sınırı aşan tutar `Reporting.InvalidAmount` (400). Yürürlükteki hedef SQL'de seçilir (bellekte gruplama yok).

## Kapsam dışı / bağımlılık
- Masa/slot anlık verisini sağlayan sorgu sözleşmeleri (GamingFloor Contracts) ve adaptörü ayrı iş; o zamana kadar `ILiveFloorSource` boş döner (KK4).
- Mobil bildirimin gönderimi (push), TV ekranı arayüzü (web).
