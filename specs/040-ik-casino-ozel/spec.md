# Spec 040: İK casinoya özel: geçmiş kontrolü, personel oyun yasağı, kara liste; gelişim kayıtları

Modül: HumanResources · Ürün: S Plus · Durum: Tamamlandı (04.12.2026)
Ekranlar: hr.background_checks, hr.gaming_ban, hr.blacklist, hr.performance, hr.discipline, hr.recruitment

## Kabul kriterleri
- KK1: `hr.background_checks:record` personel/aday geçmiş kontrolü kaydeder (tür, sonuç Pending/Passed/Failed, geçerlilik); append-only; en son kayıt güncel sayılır.
- KK2: Personel oyun yasağı: `hr.gaming_ban:add` personele oyun yasağı koyar (gerekçe zorunlu). Personel oyuncu olarak da kayıtlıysa (`hr.employees:link_player`)
  `HumanResources.Contracts.IStaffGamingBanQuery` o oyuncu için `IsBanned` döner; GamingFloor/Finance bunu mevcut `IPlayerStatusQuery` kalıbı gibi ileride sorar (bu modül onlara dokunmaz).
  Kaldıran kişi ekleyen olamaz (dört göz, `hr.gaming_ban:remove`). Yasak olayı `StaffGamingBanChangedV1` PlayerId ile yayımlanır.
- KK3: Personel kara listesi: `hr.blacklist:add` kimlik (tür+no kör indeks) ve ad ile kaydeder; kara listedeki kimlik işe alınamaz (kayıt ve adaydan işe alım reddedilir).
  Kaldırma dört gözlüdür.
- KK4: Performans değerlendirme (`hr.performance:record`): dönem, puan 1–5, yorum; append-only. Disiplin kaydı (`hr.discipline:record`): tür (Verbal, Written, Final, Suspension),
  tarih, açıklama; append-only. Serbest metinde kişisel/sağlık verisi yazılmaz uyarısı.
- KK5: İşe alım/aday takibi (`hr.recruitment:manage|hire`): aday (ad, soyad, iletişim şifreli, pozisyon), aşamalar Applied → Interview → Offer → Hired/Rejected/Withdrawn;
  geçerli geçişler zorunlu; Hired yalnız `hire` yetkisiyle ve personel kaydına dönüşür (KK3 kara liste kontrolü dahil). Aşama geçmişi append-only.
- KK6: Eğitim kaydı yoktur. Her adım denetime düşer (`StaffChangedV1`).
