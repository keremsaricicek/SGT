# Spec 043: Kat hizmetleri, bakım, SPA ve toplantı salonu

Modül: Hotel · Ürün: S Vista · Durum: Kod tamam · Değer hareketi: SPA/toplantı kalemi folioya yazılır (Spec 042 kuralları)
Ekranlar: hotel.housekeeping, hotel.maintenance, hotel.services

## Kabul kriterleri
- KK1: Oda temizlik durumu: Dirty, Cleaning, Clean, Inspected, OutOfOrder. Geçişler: Dirty→Cleaning→Clean→Inspected; Clean/Inspected→Dirty (kullanım sonrası). Check-out odayı Dirty yapar.
  `hotel.housekeeping:update` Dirty→Cleaning→Clean yapar; `hotel.housekeeping:inspect` Clean→Inspected yapar ve denetleyen, odayı Clean yapan kullanıcıdan farklı olmalıdır. OutOfOrder'a yalnız bakım talebi geçirir.
- KK2: `hotel.maintenance:create` bakım talebi açar: oda veya alan etiketi (biri zorunlu), açıklama (en çok 500, kişisel/sağlık verisi yazılmaz), öncelik (Low, Normal, High, Urgent). `OutOfOrder` işaretliyse oda satışa kapanır; dolu (Giriş yapmış) oda OutOfOrder yapılamaz.
  Durum: Open→InProgress→Resolved (`hotel.maintenance:update`). Çözümde oda, başka açık OutOfOrder talebi yoksa Dirty'ye döner.
- KK3: Müsaitlik hesabı OutOfOrder odaları envanterden düşer (Spec 041 KK6).
- KK4: `hotel.services:define` hizmet kaynağı tanımlar: kod, ad, tür (Spa, MeetingRoom), para birimi, saatlik fiyat (KDV dahil), vergi oranı.
- KK5: `hotel.services:book` rezervasyon yapar: kaynak, başlangıç/bitiş (en çok 12 saat, bitiş > başlangıç, başlangıç geçmişte olamaz), isteğe bağlı otel rezervasyonu. Aynı kaynakta çakışan Booked yoktur (kaynak başına advisory kilit + SQL kontrol).
  Fiyat = saatlik fiyat × süre (saat), 2 ondalık AwayFromZero, anlık görüntü.
- KK6: `hotel.services:complete` Booked'ı tamamlar; otel rezervasyonu bağlıysa (Giriş yapmış olmalı) fiyat folioya Spa/MeetingRoom kalemi olarak yazılır; anahtar rezervasyon kimliğidir (tekrarda ikinci kalem yok). `cancel` (başlangıçtan önce) ve `no_show` kalem üretmez.
- KK7: Çamaşırhane ayrı rezervasyon gerektirmez; Spec 042 KK1 `Laundry` kalemiyle folioya yazılır.
- KK8: Tüm adımlar denetim olayı (`HotelChangedV1`) ve outbox üretir; listeler imleçli.

## Dışı
Temizlik görevlisi vardiya atama (İK), minibar, kayıp eşya.
