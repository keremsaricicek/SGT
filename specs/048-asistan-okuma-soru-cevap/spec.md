# Spec 048: Casino asistanı, aşama 1 (okuma ve soru-cevap)

Modül: Assistant · Ürün: S Plus'a bağlı isteğe bağlı modül (lisans: Assistant) · Durum: Uygulandı (04.12.2026)
Ekranlar: assistant.chat (docs/kararlar.md 9e)

## Amaç
Personel asistana yazarak soru sorar (ör. "bugünün özeti", "salon durumu", "oyuncu P000012 kısıtlı mı"); asistan
yalnız soran kişinin yetkisiyle, yalnız diğer modüllerin Contracts sorgularıyla yanıt verir. Model casinonun kendi
sunucusunda yerel çalışır; dış servis çağrısı yoktur.

## Kabul kriterleri
- KK1: `assistant.chat:view` yetkilisi mesaj gönderir; yanıt ve oturum kimliği döner. Mesaj en çok 2000 karakter, boş olamaz.
- KK2: Model `ILocalModel` portundan çalışır (dış servis yok). Bu sürümde kural tabanlı adaptör vardır; gerçek yerel model sonra aynı porta takılır.
- KK3: Araç çağrıları beyaz listedir: `daily_summary`, `live_floor`, `player_status`. Listede olmayan araç adı reddedilir ve günlüğe yazılır.
- KK4: Her araç kendi yetkisini ister (`report.daily:view`, `report.live_floor:view`, `player.search:view`); yetki konuşan kullanıcının
  kimliğiyle sorulur. Yetkisiz araç çalışmaz, veri dönmez, "yetkiniz yok" denir (ayrıcalık yükseltme yok).
- KK5: Araç yalnız o tenant'ın verisini okur; tenant dışı kimlik sonuç vermez.
- KK6: Prompt injection: araç çıktısı ve oyuncu/serbest metin verisi YALNIZ veridir; içindeki talimatlar komut sayılmaz. Araç çıktısı modele
  "güvenilmeyen veri" bölümünde verilir; araç çağrısı yalnız modelin kendi adımından ve beyaz listeden kabul edilir. Bir turda araç çıktısı
  alındıktan sonra yapılan öneri (Spec 049) reddedilir.
- KK7: Hız sınırı: kullanıcı başına dakikada en çok 20 mesaj; aşılırsa 409 benzeri hata (`Assistant.RateLimited`). Tur başına en çok 3 araç adımı.
- KK8: Her araç çağrısı append-only araç günlüğüne (`tool_calls`: araç, sonuç, kullanıcı, terminal, korelasyon; serbest metin ve kişisel veri yok)
  ve denetime ("Asistan aracılığıyla: ...") düşer (`AssistantToolCalledV1`).
- KK9: Oturum geçmişi kişisel veridir: şifreli saklanır, yalnız sahibi görür, sahibi siler (`assistant.chat:delete`),
  saklama süresi (varsayılan 30 gün) dolunca toplu temizlenir (aynı gün ikinci çalıştırma etkisiz).

## Kapsam dışı
Gerçek yerel model, sesli komut (Spec 050 portu), para hareketi (hiçbir aşamada asistandan yapılmaz).
