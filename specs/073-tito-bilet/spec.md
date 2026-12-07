# Spec 073: TITO bilet yaşam döngüsü (basma, kasada ödeme, iptal, süre dolumu, mutabakat)

Modül: Slot (+ Finance küçük ekleme) · Ekran: `slot.tito` (issue_manual, machine_redeem, void, void_approve, expire; view), `cage.tito` (redeem, approve; view) · Durum: sunucu uygulandı (yapım listesi #27)

## Durumlar
Issued → RedeemPending → Redeemed (kasa nakit) · Issued → RedeemedAtMachine (makineye kredi, nakit yok) · Issued → VoidPending → Voided | Issued (iptal dört gözlü, tek sefer) · Issued → Expired.

## Kabul kriterleri
- KK1 Basım (`slot.tito:issue`): doğrulama numarası 8–24 rakam (tenant'ta benzersiz), varlık no, tutar > 0 (2 ondalık, < 1 milyar), TRY/EUR/GBP/USD, basım zamanı (±5 dk/1 yıl penceresi), geçerlilik 1–365 gün (varsayılan 30). `ticketId` istemci idempotency anahtarı: aynı içerik aynı bilet; farklı içerik 409; numara başka biletteyse 409.
- KK2 Kasada bozdurma (`cage.tito:redeem`, numarayla): Issued ve süresi dolmamış bilet RedeemPending olur, `TitoRedemptionRequestedV1` Finance'te bekleyen nakit ödemesi açar (`StaffPayoutKind.Tito`, kimlik deterministik: tek ödeme). Tekrar istek aynı sonucu döner, ikinci olay yok. Süresi dolmuş 409, bilinmeyen 404.
- KK3 Ödeme: kasiyer açık vardiyasından yalnız NAKİT öder (`/api/v1/tito-payouts/{id}/pay`, ledger, çekmece yetmezse red); personel/handpay uçları Tito kaydını görmez. `StaffPayoutChangedV1` (Tito, Applied) bileti Redeemed yapar (inbox idempotent).
- KK4 Makine girişi (`slot.tito:issue`): bilet RedeemedAtMachine; nakit/Finance etkisi yok; aynı makineyle tekrar etkisiz, başka makine 409.
- KK5 İptal: istek (`slot.tito:void`, açıklama zorunlu) bileti bozdurulamaz yapar; karar (`slot.tito:void_approve`) isteyenden farklı kişi (403/409). Red → Issued; reddedilen iptal tekrar istenemez (tek sefer).
- KK6 Süre dolumu (`slot.tito:expire`): süresi geçmiş Issued biletler Expired; deterministik, 500'lük partilerle (çağrı başına ≤10 parti), ikinci çalıştırma etkisiz; eşzamanlı çalıştırma sürüm çakışmasıyla 409. RedeemPending bilet etkilenmez.
- KK7 Mutabakat (`GET /api/v1/slot/tito/reconciliation?from&to`, ≤366 gün): para birimi başına basılan = kasadan ödenen + makineye giren + iptal + süresi dolan + ödeme bekleyen + iptal bekleyen + açık + gecikmiş; `balanced` bayrağı. Gruplama SQL'de.
- KK8 DB: bilet silinemez; asıl alanlar (numara, tutar, süre) değişmez; yalnız izinli durum geçişleri; iptal isteyen ≠ karar veren CHECK; durum-alan tutarlılığı CHECK; PK `(tenant_id, id)`, UNIQUE `(tenant_id, validation_number)`; xmin eşzamanlılık.
- KK9 Denetim: her adım `SlotChangedV1` (Actor, Terminal, ReasonCode, CorrelationId).
## Güvenlik kuralları (güvenlik taraması)
- KG1 Elle basım ayrı sıkı izin (`slot.tito:issue_manual`); bilet kayıtlı bir makineye ve makinenin para birimine bağlı (yoksa 400 `Slot.TitoMachineMismatch`). Güvenilir cihaz/entegrasyon kaynağından (ISlotDataSource) otomatik basım ayrı iştir; o gelince elle yol kapatılabilir.
- KG2 Bilet başına tutar üst sınırı 100.000 (üstü basılamaz); doğrulama numarası tenant'ta UNIQUE.
- KG3 Eşik üstü (> 5.000, bilet para biriminde; tesis ayarı ayrı iş) bozdurma dört gözlüdür: istek RedeemApproval olur, `cage.tito:approve` sahibi ikinci kişi onaylayana dek Finance ödemesi açılmaz (`/tito/{id}/redeem-decision`); DB tetikleyicisi onaysız geçişi reddeder. Red → Issued (yeniden istenebilir).
- KG4 Bileti basan kişi bozduramaz ve onaylayamaz (403 `Slot.TitoSameActor`; DB CHECK `redeem_by <> issued_by`).
## Not / sınırlar
RedeemPending bilet geri alınamaz (Finance ödemesi bekler). Süre dolan tutarın muhasebe geliri (yükümlülük kapanışı) ayrı iştir; olay `TitoExpired` denetimi taşır. Kısıtlı oyuncu kontrolü yok (bilet oyuncuya bağlı değil). Makine sayaçlarına (ticket-in/out) otomatik bağlama kapsam dışı.
