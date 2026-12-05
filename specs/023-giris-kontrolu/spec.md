# Spec 023: Giriş kontrolü ve kart okuyucu portu

Modül: CasinoPlayer · Ürün: S Plus · Durum: Taslak (03.12.2026)
Ekran: player.entry (giriş kapısı) · Karar: kararlar.md 9b (RFID, cihaz bağımsız adaptör sözleşmesi)

## Amaç
Kapıdaki görevli oyuncu kartını okutur veya numarasını girer; sistem girişe izin verir, uyarıyla verir ya da reddeder.
Cihaz markası henüz belli değildir: okuyucu bir porttur, vendor kodu yalnızca adaptörde olur.

## Kabul kriterleri
- KK1: `player.entry:check` kart numarası (elle) veya okuyucudan (`readFromDevice`, terminal `X-Terminal`) gelen kartla giriş kontrolü yapar.
- KK2: Kart tanınmıyorsa veya iptalse karar `Denied/UnknownCard`. Oyuncu kaydı olmayan kart için geçmiş yazılmaz.
- KK3: Oyuncunun engelleyen kısıtı (yasak, kendini dışlama) varsa `Denied/Restricted` (yaştan önce denetlenir).
- KK4: Yaş, asgari giriş yaşından küçükse `Denied/Underage`. Asgari yaş tesis ayarıdır, varsayılan 21; 18–30 aralığında.
- KK5: Kara listedeki (Blacklisted) oyuncu GİRER: karar `AllowedWithWarning` ve uyarı `Blacklisted` döner; engellenmez.
- KK6: Aksi halde `Allowed`. Her karar (tanınan oyuncu için) geçmişe `EntryAdmitted` / `EntryWarned` / `EntryDenied` olarak
  yazılır; detay yalnızca neden adıdır; ziyaret geçmişi buradan oluşur.
- KK7: `ICardReader` portu: okuma sonucu kart numarasıdır. Gerçek cihaz adaptörü sonra yazılır; o zamana dek
  Infrastructure'daki `UnconfiguredCardReader` "okuyucu yapılandırılmadı" hatası verir (409). Testler sahte okuyucu kullanır.
- KK8: `player.entry:configure` asgari yaşı değiştirir; gerekçe zorunludur; önce/sonra değeri denetime düşer
  (`EntrySettingsChangedV1`, kişisel veri yok). `player.entry:view` ayarı okur.
- KK9: Kart numarası ve okuyucu yoksa istek 400 döner.

## Kapsam dışı
Belge (kimlik) okuyucu ile giriş, kapı kilidi/turnike, ziyaret raporu, ayar değişikliğinde dört göz (ana veri onayı işi, kararlar 9d-27).
