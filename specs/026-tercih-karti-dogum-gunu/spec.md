# Spec 026: Oyuncu tercih kartı ve doğum günü

Modül: CasinoPlayer · Ürün: S Plus · Durum: Taslak (03.12.2026)
Ekranlar: player.preferences, player.birthdays · Karar: kararlar.md 9d madde 14 ve 19

## Amaç
Host, oyuncunun içki, masa, krupiye ve sigara tercihini kartında tutar. Doğum günü yaklaşan oyuncular listelenir;
günlük iş doğum günü olayını yayar, böylece Loyalty/host hatırlatması ve comp önerisi kurulabilir.

## Kabul kriterleri
- KK1: `player.preferences:edit` tercih kartını günceller: içki, masa, krupiye (her biri en çok 100 karakter), sigara
  (İçer / İçmez / Fark etmez), not (en çok 300). Boşluklar temizlenir, boş metin null olur. Değişiklik geçmişe düşer (detay boş).
- KK2: `player.preferences:view` tercih kartını okur.
- KK3: `player.birthdays:view` verilen günden başlayarak en çok 31 günlük doğum günlerini listeler (en çok 200 satır;
  oyuncu no, ad, doğum günü tarihi, host). Yaş/doğum yılı dönmez.
- KK4: Günlük iş (`player.birthdays:publish`, belirli işletme günü için) o gün doğum günü olan her oyuncu için bir
  `PlayerBirthdayV1` olayı yayar. 29 Şubat doğumlular artık olmayan yıllarda 28 Şubat'ta kutlanır.
- KK5: Olay kimliği (tenant, oyuncu, yıl)dan deterministiktir. İş aynı gün için tekrar çalıştırılırsa yeni olay yayılmaz
  (yıl başına oyuncu başına tek bildirim satırı; yarışta benzersizlik kısıtı korur).
- KK6: Olay kişisel veri taşımaz: oyuncu kimliği, oyuncu no, tarih, host kullanıcı kimliği.
- KK7: Gelecek tarih için iş çalıştırılamaz (en çok bugün); 366 günden eski tarih reddedilir.

## Kapsam dışı
Zamanlayıcı (gece işi) kurulumu; olayı tüketen Loyalty hatırlatması ve comp önerisi (ayrı modül).
