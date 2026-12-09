# Spec 059: Otel fiyat planı, sezon fiyatı, kısıtlar

Modül: Hotel

## Kabul kriterleri
- KK1: Fiyat planı oda tipine bağlıdır (kod tenant içinde tekil, taban fiyat, asgari gece); sezon aralığı [başlangıç, bitiş), plan içinde çakışmaz (DB dışlama kısıtı), fiyat > 0.
- KK2: Kısıtlar: asgari gece, girişe kapalı (CTA), çıkışa kapalı (CTD); ihlal ayrı hata kodu döner.
- KK3: Rezervasyon planla fiyatlanır: gece gece tutar + toplam rezervasyona anlık görüntü olarak yazılır; plan sonradan değişse rezervasyon değişmez. Plan oda tipiyle uyuşmalı ve aktif olmalı.
- KK4: Oda ücreti gece kayıtları rezervasyonun gece fiyatıyla yazılır. Tüm komutlar idempotency anahtarlıdır (aynı anahtar aynı sonuç, farklı içerik çakışma).
- KK5: İzinler `hotel.rate_plans:*` ekran kataloğunda; fiyat hesabı `GET /quote`.
- Kapsam dışı: kanal fiyatları, paket/ek hizmet fiyatı.
