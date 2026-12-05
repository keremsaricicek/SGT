# Spec 041: Oda tipi, oda envanteri, misafir, rezervasyon, giriş

Modül: Hotel · Ürün: S Vista (S Plus olmadan çalışır) · Durum: Kod tamam · Değer hareketi yok (folio Spec 042)
Ekranlar: hotel.room_types, hotel.rooms, hotel.guests, hotel.reservations, hotel.frontdesk
Kaynak: `docs/kararlar.md` Otel (S Vista): rezervasyon, resepsiyon. Opera/Elektra adaptörü yoktur; rakip ekranı/kodu kopyalanmaz.

## Amaç
Otel kendi oda envanterini, misafirini ve rezervasyonunu S Vista'da tutar. Casino host/marketing'in mobil konaklama talebi
(Spec 044) aynı rezervasyon akışına talep olarak girer; farklı bir kullanıcı onaylar.

## Kabul kriterleri
- KK1: `hotel.room_types:define` oda tipi tanımlar: kod (en çok 20, tenant içinde benzersiz), ad, azami kişi 1–10, para birimi (TRY/EUR/GBP/USD),
  gecelik fiyat (KDV dahil, > 0, en çok 2 ondalık), vergi oranı (0–100, yapılandırılabilir). Tanım istemci kimliğiyle idempotenttir.
- KK2: `hotel.rooms:define` oda tanımlar: oda numarası (en çok 10, harf/rakam/tire, tenant içinde benzersiz), kat, oda tipi. Başlangıç durumu Dirty'dir (ilk temizlikten sonra satılabilir).
- KK3: `hotel.guests:create` misafir kaydeder: ad, soyad, uyruk (ISO 2 harf), isteğe bağlı doğum tarihi, belge türü + numarası, telefon. Belge numarası ve telefon
  şifreli saklanır (`IPersonalDataProtector`), belge araması kör indeksle yapılır; ekranda belge numarasının yalnız son 4 hanesi görünür.
  Aynı belge türü + numarası ile ikinci misafir kaydedilemez. Serbest metin alanı yoktur; denetim özetinde kişisel veri bulunmaz (yalnız misafir kimliği).
- KK4: `hotel.reservations:create` (resepsiyon) rezervasyon açar: oda tipi, giriş/çıkış tarihi (çıkış > giriş, en çok 60 gece, giriş geçmişte olamaz), kişi sayısı (oda tipi azami kişisini aşamaz),
  isteğe bağlı misafir. Gecelik fiyat, para birimi ve vergi oranı oda tipinden anlık görüntü olarak saklanır; sonraki oda tipi değişikliği rezervasyonu etkilemez. Kaynak `FrontDesk` ise doğrudan Onaylı açılır.
- KK5: Kaynak `CasinoHost` veya `Marketing` ise (Spec 044) rezervasyon `Requested` doğar; `hotel.reservations:approve` yetkilisi onaylar veya reddeder; karar veren, talebi açan kullanıcı olamaz (dört göz). Onayda müsaitlik yeniden okunur.
- KK6: Müsaitlik: oda tipi için tarih aralığında boş sayısı = (OutOfOrder olmayan oda sayısı) − (aralıkla çakışan Onaylı/Giriş yapmış rezervasyonlar). Çakışma günü: giriş ≤ gün < çıkış. Müsaitlik kontrolü ve kayıt oda tipi başına advisory kilit altındadır; aşırı satış yapılamaz.
- KK7: `hotel.reservations:cancel` Onaylı rezervasyonu iptal eder; `hotel.frontdesk:no_show` giriş tarihi geçmiş Onaylı rezervasyonu NoShow yapar. Giriş yapmış rezervasyon iptal edilemez. Gerekçe kodu zorunlu.
- KK8: `hotel.reservations:assign_guest` misafiri (yeniden) atar (yalnız Onaylı/Requested).
- KK9: `hotel.frontdesk:check_in`: rezervasyon Onaylı, giriş tarihi gelmiş (≤ bugün), misafir atanmış ve belgesi kayıtlı, oda aynı tipte, Clean/Inspected durumunda ve başka bir Giriş yapmış rezervasyonda değil (DB'de kısmi UNIQUE `(tenant, oda) WHERE status='CheckedIn'`). Başarıda oda ataması yapılır.
- KK10: Listeler imleçli/sayfalıdır, filtre SQL'de, `Take`'ten önce. Her adım `Actor`, `Terminal`, `ReasonCode`, `CorrelationId` ile denetim olayı (`HotelChangedV1`, `HotelReservationChangedV1`) üretir.
- KK11: Tüm komutlar istemci kimliğiyle idempotenttir; aynı kimlik farklı içerikle `Hotel.DuplicateRequestMismatch` (409) döner. Eşzamanlılık: xmin + touch sayacı → 409.

## Dışı
Folio ve check-out (042), kat hizmetleri (043), casino bağlantısı (044), online kanallar, acente faturası, kapı kilidi/oda kartı basımı.
