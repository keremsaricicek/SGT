# Spec 067: Slot oyuncu oturumu ve slot puanı

Modül: Slot + Loyalty (tüketici) · Ekran: `slot.sessions` (card_in, card_out) · Durum: sunucu uygulandı

## Kabul kriterleri
- KK1 Kart tak (`slot.sessions:card_in`): kısıtlı oyuncu reddedilir (403), bilinmeyen oyuncu 404; makinede ve oyuncuda en çok bir açık oturum (409; DB kısmi UNIQUE). Başlangıç sayaçları makinenin son okumasıdır. `sessionId` idempotency.
- KK2 Kart çıkar (`slot.sessions:card_out`): sayaç farkı (oynanan, kazanç/çıkan, jackpot, oyun) ve teorik kazanç (oynanan × teorik hold, aşağı) ile `SlotSessionEndedV1`; tekrar etkisiz; sayaç geri gittiyse 409.
- KK3 Loyalty mevcut kural motoruyla puan verir (TRY dışı kurla); kaynak anahtarı SHA-256("slot-session:{tenant}:{oturum}") türetilmiş kimliktir (masa rating kimlikleriyle çakışmaz); yalnız ekleme, daha önce kazanılmışsa düzeltme yok; inbox idempotent.
- KK4 `GET /sessions?playerId=` oyuncunun oynadığı/kazandığı oturumları listeler.
- KK5 DB: başlangıç alanları değişmez, kapanmış oturum değişmez, silinemez.
