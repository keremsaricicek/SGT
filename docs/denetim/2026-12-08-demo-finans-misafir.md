# Demo düzeltmesi, Finance promosyon/turnuva tüketicileri, misafir profili (08.12.2026)

## 1. Demo testleri (17 kırmızı)
- Kök neden: `FoodBeverageSeeder` 3.000 TRY yemek comp'u verip rastgele (2-4 kalem x 1-3 adet) toplamlı adisyonu comp ile kapatıyordu; toplam comp'u aşınca `FoodBeverage.CompInsufficient`. Önceki rastgele dizi tesadüfen tutuyordu, Loyalty değişikliği rastgele akışı kaydırdı.
- Düzeltme: comp 9.000 TRY (en kötü adisyon 6.240; tek işlem tavanı 10.000, günlük 50.000 içinde). Comp onayı artık `Try` değil `Do`: sessiz hata yok.

## 2. Finance PromoCash (Loyalty olayları -> kasa)
- Tüketiciler: `TournamentEntryFeeCollectedV1` (nakit girişi), `TournamentEntryFeeRefundedV1` (iade çıkışı), `TournamentPrizeAwardedV1` (ödül çıkışı), `FreePlayRedeemedV1` (nakit etkisi YOK; yalnız maliyet kaydı, TRY karşılığıyla).
- Tablo `finance.promo_cash_movements`, kimlik (tenant, tür, kaynak) hash'i; inbox + kaynak tekilliği ile idempotent. Ödül kaynağı (turnuva, yer).
- Giriş ücreti: işlemi yapanın açık vardiyası varsa çekmeceye, yoksa görünür Pending. Çıkışlar (iade, ödül) HER ZAMAN Pending; olayı başlatandan FARKLI kasiyer uygular (`PromoCashSameActor`, DB tetikleyicisi de zorlar). İade için asıl ücret çekmeceye alınmış ve tutarı aşmıyor olmalı; ücret kaydı henüz yoksa olay yeniden denenir.
- Tutar üst sınırı 10.000.000 (Rejected `PromoCashAboveCeiling`, DB CHECK); bozuk para birimi/tutar Rejected (poison olay yok).
- Defter: `TournamentCash` hesabı, tür `TournamentEntryFee/EntryRefund/PrizePayout`; ters kayıt yok. Tetikleyiciler: silinemez, yalnız Pending->Applied, çekmece işlemi ile iki yönlü eşleşme.
- Uçlar: GET `/api/v1/promo-cash?status&kind&cursor&limit` (`cage.promo_cash:view`), POST `/{id}/apply` (`cage.promo_cash:apply`). Tenant kapsamlı.
- Testler: `PromoCashTests` (15), `PromoCashApiTests` (PostgreSQL: tetikleyiciler, paralel uygulama, dört göz).
- Açık: Accounting'in promosyon gideri tüketicisi yok (FreePlay maliyeti Finance'te kayıtlı); turnuva ödül havuzu üst kontrolü Loyalty'de.

## 3. Hotel misafir profili
- `PUT|GET /api/v1/hotel/guests/{id}/profile`: VipLevel (None/Vip/Vvip), Preferences (<=500), Notes (<=1000). İzinler `hotel.guests:update_profile` / `view_profile`.
- Tercih ve not AES-GCM şifreli; denetim olayı serbest metin içermez; boş metin temizler; aynı değer etkisiz; anonimleştirme profili temizler, anonim misafir güncellenmez (tetikleyici de zorlar); xmin ile 409. `GuestView.VipLevel` eklendi.
- Serbest metne kişisel/sağlık verisi yazılmaması uyarısı OpenAPI açıklamasında.
- Testler: `GuestProfileTests`, `GuestProfileApiTests`.

## 4. Katalog ve sözleşme
- ScreenCatalog 155 ekran (cage.promo_cash); OpenAPI güncellendi.
