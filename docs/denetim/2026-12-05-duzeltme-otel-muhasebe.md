# Düzeltme: Otel + Muhasebe (finans denetçisi bulguları) — 2026-12-05

1. YÜKSEK Comp/misafir: `Reservation.AssignGuest` casino kaynaklı rezervasyonda atanmış misafiri yalnız aynı oyuncuya bağlı misafirle değiştirir (`GuestChangeForbidden`).
   Comp ödemesinde `CompPaymentAuthorizer` her seferinde yeniden denetler: casino talebi + `guest.PlayerId == reservation.PlayerId` (bağ belge eşleşmesiyle kurulur) + comp hakkı (`CompGuestMismatch`). Test: `FolioTests.Comp_Cannot_Be_Spent_After_Guest_Swapped_To_Unlinked_Guest`.
2. Depozito iadesi: `HotelFolioChangedV1`'e isteğe bağlı `IsDeposit` ve `SourceId` eklendi (geriye uyumlu, V2 gerekmedi; ters kayıt orijinalin değerini taşır). Muhasebe iade için depozito anahtarını negatif yazar; folio alacağı etkilenmez.
3. F&B: oda hesabından gelen (SourceId dolu) kalemin folio'da iptali `fb.room_charge`'ı negatif yazar (alacak kapanır). Elle girilen F&B kalemi (SourceId yok) yeni `hotel.charge.food_beverage` anahtarıyla gelir tanır; iki yol birbirini dışlar.
   Açık not: reddedilen eşleşmeyen F&B kalemi için fb.room_charge alacağı kapanmıyor (ayrı karar gerekir).
4. AddFolio migration yerinde düzenlendi: `guard_decisions` Pending'de talep alanlarını kilitler; `ck_folio_reversals_four_eyes` ve `ck_tax_rate_proposals_four_eyes` CHECK. Up→Down→Up (HotelMigrationTests) geçti.
5. Özellik testi (bakiye = hareket toplamı, 4 tohum x 300 işlem) ve paralel ödeme testi (aşırı ödeme yok, aynı anahtar tek kayıt).
6. `HotelRules.MaxAmount` = 100.000.000; aşan tutar 400 (DB 500 değil).

Test: tam `dotnet test Sgt.slnx` yeşil, build uyarısız. OpenAPI değişmedi.
