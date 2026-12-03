# Oyuncu kolu: CasinoPlayer (Spec 020, 021, 023, 024, 026) - 03.12.2026

Dal: faz0/proje-paketi. Denetçi çalıştırılmadı (talimat); toplu denetimde bakılacaklar aşağıda.

## Yapılan
- 020: `player_history` (ekle-oku, tetikleyici), host atama (`players.host_id`), `IHostPortfolioQuery`, tek oyuncu konumu (`IPlayerLocationSource`; masa adaptörü GamingFloor `IPlayerLocationQuery` üzerinden, slot kaynağı yok).
- 021: belge yükleme/indirme/arşiv; içerik base64 -> `IPersonalDataProtector` -> `IPlayerDocumentStore` (dosya sistemi adaptörü); dosya adı şifreli; SHA-256 doğrulama; tetikleyici silmeyi engeller. Kök dizin: `CasinoPlayer:DocumentRoot`.
- 024: `Blacklisted` türü (yalnız uyarı); `IsRestricted` yalnız Banned/SelfExcluded; `PlayerStatusDto` isteğe bağlı `HasWarning`, `ActiveRestrictions`; yinelenen aktif tür 409; engelli oyuncuya kart verilmez; kısıt listeleme uçları; kısıt tablosu tetikleyicisi.
- 026: tercih kartı; `PlayerBirthdayV1` (deterministik EventId), `birthday_notices` birleşik anahtarı, günlük iş ucu `POST /players/birthdays/publish`.
- 023: `CheckEntryHandler`, `EntryPolicy` (kısıt > yaş > uyarı), `ICardReader` (+ `UnconfiguredCardReader`), asgari yaş ayarı (varsayılan 21, 18-30) ve `EntrySettingsChangedV1`.
- Yeni ekranlar: player.host, player.documents, player.preferences, player.birthdays, player.entry (katalog 58). OpenAPI yenilendi.

## Denetçiye notlar
- Giriş ayarı (asgari yaş) değişikliği dört gözlü DEĞİL; önce/sonra denetime düşer (kararlar 9d-27 ana veri onayı işi).
- Tanınmayan kart için geçmiş yazılmaz (oyuncu yok).
- Doğum günü işi için zamanlayıcı yok; uç elle/harici tetikleyiciyle çağrılır. Tüketici (Loyalty) yok.
- Geçmiş yalnız CasinoPlayer işlemlerini kapsar; kasa/oyun geçmişi olay tüketimiyle sonra.
- Eski oyuncular için geçmiş geriye dönük doldurulmadı. Belge yükleme dosyası yazıp commit başarısızsa yetim şifreli dosya kalabilir (zararsız).
- Spec 021/024 migration'larında tetikleyici fonksiyonları (`guard_*`, `reject_record_mutation`) elle eklendi.
- Ortak çalışma ağacında Loyalty'nin `loyalty.comp` katalog satırı 021 commit'ine karıştı (zararsız).
