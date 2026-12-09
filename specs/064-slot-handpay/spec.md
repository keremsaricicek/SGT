# Spec 064: Handpay / jackpot (kayıt → dört göz → kasa ödemesi)

Modül: Slot + Finance (küçük ekleme) · Ekran: `slot.jackpot` (record, approve), `cage.handpay` (pay) · Durum: sunucu uygulandı

## Kabul kriterleri
- KK1 Kayıt (`slot.jackpot:record`): varlık numarası, tür (Jackpot/CancelCredit), tutar > 0 (2 ondalık), para birimi, olay zamanı, açıklama, isteğe bağlı oyuncu. `handpayId` istemci idempotency anahtarı (aynı içerik aynı kayıt; farklı içerik 409).
- KK2 Vergi kesintisi: kayıt başına `taxPercent` (varsayılan 0 = kapalı; 0 ≤ oran < 100, 2 ondalık). Kesinti en yakına yuvarlanır (0,5 yukarı); net > 0.
- KK3 Dört göz (`slot.jackpot:approve`): kaydeden onaylayamaz (403); karar tek sefer (409). Onay `HandpayApprovedV1` üretir (AuditContext, brüt/kesinti/net).
- KK4 Finance bekleyen ödeme açar (`staff_payouts`, Kind Handpay, net tutar; inbox + deterministik kimlik: çift kayıt yok). Kasiyer (`cage.handpay:pay`) açık vardiyasından yalnız NAKİT öder (ledger, çekmece yetmezse red); personel ödeme ucu Handpay'i, handpay ucu personel kaydını görmez.
- KK5 Finance ödemesi `StaffPayoutChangedV1` (Applied) ile Slot'ta kaydı Paid yapar (idempotent).
- KK6 DB: kayıt silinemez; asıl alanlar değişmez; Pending→Approved/Rejected, Approved→Paid dışında geçiş yok; kaydeden ≠ onaylayan CHECK.
- KK7 Denetim: kayıt, onay/red, ödendi `SlotChangedV1` (Actor, Terminal, ReasonCode, CorrelationId).
## Not
Kısıtlı oyuncu: kazanılmış jackpot ödemesi engellenmez (istisna, kasıtlı). Tesis varsayılan kesinti ayarı ekranı kapsam dışı (oran kayıt başına, onaylayan görür).
