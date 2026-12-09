# Spec 073: Paket fiyat (oda + yemek/hizmet)

Modül: Hotel (#32)

## Kabul kriterleri
- KK1: Paket: oda tipi, oda kısmı (brüt gecelik) ve en çok 8 bileşen (F&B, Spa, Toplantı, Çamaşır, Diğer; brüt gecelik tutar, vergi oranı). Tanım değişmez; yalnız pasife alınır.
- KK2: Paketli rezervasyon: rezervasyon ücreti paketin oda kısmıdır; `Package` bağı.
- KK3: Gece yazımında (giriş sonrası, gece denetimi, çıkış) her gece oda ücreti + her bileşen ayrı folio kalemi olur (kendi tür/vergisi; gelir dağılımı korunur). Anahtar (rezervasyon, gece, sıra) deterministik: tekrar çift yazmaz.
- İzinler: `hotel.packages:define`, `deactivate`; rezervasyon `hotel.reservations:create`.
