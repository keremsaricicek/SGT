# Spec 071: Kapı kilidi adaptörü, oda kartı

Modül: Hotel (adaptör) (#13)

## Kabul kriterleri
- KK1: `IDoorLockAdapter` arayüzü; vendor protokolü yalnız adaptörde. Varsayılan benzetim adaptörü (`SimulatedDoorLockAdapter`).
- KK2: Kart yalnız girişli konaklamanın odası için; geçerlilik şimdi → çıkış günü 12:00 (yerel); konaklama başına en çok 4 etkin kart. Cihaz reddederse kayıt yazılmaz. KeyId idempotency anahtarı.
- KK3: Kart iptali: cihaz iptali başarısızsa hata; tekrar iptal etkisiz. Çıkışta tüm etkin kartlar iptal edilir; cihaz erişilemese de çıkış engellenmez, iptal denetime "elle kontrol" diye yazılır.
- KK4: Basma/iptal denetim olayı üretir (kim, terminal, neden). Kart verisi saklanmaz, yalnız opak cihaz referansı.
- İzinler: `hotel.keys:issue`, `cancel`.
