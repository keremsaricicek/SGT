# Spec 072: Grup bloğu (allotment) ve grup ana folio

Modül: Hotel (#31)

## Kabul kriterleri
- KK1: Blok: kod, tarihler, kesinti tarihi (≤ giriş), para birimi, oda tipi satırları (oda sayısı, brüt gecelik fiyat). Tanım değişmez; yalnız iptal. Blok tanımında yeterli boş oda aranır.
- KK2: Kesinti tarihine (dahil) kadar bloktaki alınmamış odalar serbest satışa kapalıdır (müsaitlikten düşer); sonra serbest kalır. Bloktan oda alma blok fiyatıyla, kota ve kesinti kontrollü; `Block` bağı.
- KK3: Ana (master) folio blok kimliğiyle açılır; üye masrafı mevcut aktarım kurallarıyla (Spec 062) ana folioya aktarılır; ana folio tahsilatı bakiyeyi aşamaz.
- KK4: Kapatma/iptal: etkin üye varken reddedilir; ana folio bakiyesi sıfırsa kapanır.
- Not: ana folio satırı `folios.reservation_id = blok kimliği` taşır; bu yüzden rezervasyona yabancı anahtar kaldırıldı.
- İzinler: `hotel.groups:define`, `pickup`, `transfer`, `pay`, `close`.
