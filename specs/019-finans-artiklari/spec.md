# Spec 019: Finans artıkları

Önceki finans spec'lerinde (011, 015, 018, 022) ertelenen dört iş.

- KK1 Nakit comp ödemesi: `finance.cash_comp_payouts` Pending kaydı kasiyer çekmecesinden fiilen ödenir. Kasiyer (vardiya sahibi) öder;
  çekmeceden nakit çıkar (defter: Drawer −, CompPayout +; tür `CashCompPayout`). Tutar tesis eşiğinin (TRY karşılığı) altındaysa anında, eşik ve üstündeyse
  Pending → AwaitingApproval, ikinci kişi onaylayınca ödenir (reddedilirse Pending'e döner). Ödeme anahtarı comp kimliğidir (idempotent; tekrar istek aynı sonucu döner).
  Kısıtlı oyuncuya ödenmez; tek işlem tavanı ve kasiyer başına günlük toplam limiti vardır; ters kayıt yapılamaz. Her adım `CashCompPayoutChangedV1` olayı üretir.
- KK2 Günlük kasa özeti (Spec 011) oyuncu hesabı (buy-in, cash-out, discount), marker (verilen, geri ödenen), kripto (onaylanan) ve nakit comp ödemesi toplamlarını içerir (geriye uyumlu alan ekleme).
- KK3 Ana kasa bakiye = defter tutarlılık kontrolü: bakiye satırları ile ana kasa defter toplamı karşılaştırılır; fark listelenir.
- KK4 Tesis ayarı: tavan, eşik, kur sapması, discount tavanı ve nakit comp limitleri `facility_settings` sürümlerinde tutulur; değişiklik önerilir (`settings.finance:propose`),
  ikinci kişi onaylar (`settings.finance:approve`), onay yeni sürüm ekler (append-only). Ayar yoksa güvenli sabit varsayılan geçerlidir.
