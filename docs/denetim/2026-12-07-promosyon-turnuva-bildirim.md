# Promosyon, turnuva, bildirim merkezi, progressive, dealer (Spec 075-079)

## Yapılanlar
- Slot progressive (075): tanım, katkı, dört gözlü vuruş. Güvenlik: vuruş tutarı istekte dondurulur, onaylayan ExpectedAmount gönderir (uyuşmazlık 409); bekleyen vuruş varken katkı donar; hareket anahtarı (tür, istek); manuel katkı tavanı 10.000 ve her katkı denetim olayı yazar.
- Notifications modülü (076): uygulama içi bildirim, okundu/okunmadı, kullanıcı/yetki hedefi, olayla beslenir (inbox idempotent), ekleme-only.
- Loyalty promosyon/free play (077) ve turnuva (078).
- GamingFloor dealer rotasyonu ve konum (079).

## Loyalty güvenlik düzeltmeleri
1. Turnuva ödül onayında kazananların kısıtı yeniden kontrol edilir.
2. Kupon onay eşiği tesis politikasından; oyuncu günlük toplamı eşiğe eklenir; veren günlük limiti; kampanya tanımı dört gözlü (migration PromotionApproval).
3. Pasif/onaysız kampanyanın kuponu bozdurulamaz.

## Açık notlar
- Nakit etkisi yalnız olayla yayımlanır (FreePlayRedeemedV1, TournamentEntryFeeCollected/Refunded, TournamentPrizeAwarded); Finance tüketicisi YAZILMADI (sonraki iş).
- Progressive: doğrulanmış sayaç farkından otomatik katkı ve tavan üstü manuel katkıda dört göz yapılmadı (takip işi).
- Parçalama kontrolü farklı kampanyalara eşzamanlı verilen kuponlarda yarış bırakabilir (kampanya satırı kilidi yalnız aynı kampanyayı sıralar); düşük risk, günlük toplam sonraki kuponda yakalanır.
- Mevcut turnuva sıralama eşitliği kayıt zamanı sonra kayıt kimliği ile bozulur.

## Web uçları (yeni)
- Slot (/api/v1/slot): GET|POST /progressives; POST /progressives/{id}/active; POST /progressives/{id}/contributions; GET /progressives/{id}/movements; POST /progressives/{id}/hits; GET /progressive-hits; POST /progressive-hits/{hitId}/decide
- Notifications (/api/v1/notifications): GET ?unreadOnly&beforeAt&beforeId&take; GET /unread-count; POST /{id}/read; POST /read-all; POST /announcements
- Loyalty (/api/v1/loyalty): GET|POST /promotions; POST /promotions/{id}/decision|active|coupons; GET /coupons; POST /coupons/redeem; POST /coupons/{id}/void|decide; GET|POST /tournaments; POST /tournaments/{id}/registrations|withdrawals|start|scores|finish-requests|finish-decision; GET /tournaments/{id}/standings
- Floor (/api/v1/floor): POST /dealer-assignments; POST /dealer-assignments/{id}/end; GET /dealer-assignments; GET /locations
