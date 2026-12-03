# Spec 029: RFID adaptör sözleşmesi ve masa girişi

Modül: GamingFloor · Ürün: S Plus · Durum: Taslak → uygulanıyor (03.12.2026)
Ekranlar: live.rating (kart okutarak masaya giriş)

## Amaç
Oyuncu kartı RFID'lidir (kararlar 9b). Okuyucu/yazıcı markası belli değildir; GamingFloor cihaz bağımsız port ile çalışır.
RFID chip yoktur; otel oda kartı ayrıdır.

## Kabul kriterleri
- KK1: `IRfidReader` (terminalden kart UID okur) ve `IRfidWriter` (terminaldeki yazıcıya kart verisi yazar) portları Application'dadır;
  vendor kodu yalnızca Infrastructure adaptöründe olur, marka adı kodda geçmez.
- KK2: Varsayılan adaptör yapılandırılmamış hatası döner (`Floor.RfidNotConfigured`, 409); sahte adaptör (`SimulatedRfidDevice`) test ve demo içindir.
- KK3: `live.rating:start` yetkilisi kartı okutarak oyuncuyu masaya oturtur: kart okunur → kart numarasından oyuncu bulunur
  (CasinoPlayer.Contracts `IPlayerCardQuery`) → Spec 007 KK3 kuralları ve koltuk/başlangıç chip'i (Spec 027 KK7) ile rating başlar.
- KK4: Kart okunamaz veya oyuncu bulunamazsa rating açılmaz (`Floor.CardNotRecognized`, 404).
- KK5: Okuma terminali `X-Terminal` değeridir; işlem kayıtlı cihaz kuralına tabidir (Spec 027 KK2).
