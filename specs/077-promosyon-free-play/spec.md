# Spec 077: Promosyon ve free play kuponu

Modül: Loyalty · Ekran: `loyalty.promotions` (define, issue, redeem, void, approve) · Yapım listesi #35

## Kabul kriterleri
- KK1 Kampanya: kod 2–30, ad 1–100, değer tutarı > 0 (Money), son kullanma, kupon başına tek kullanım, kampanya toplam sınırı (adet), oyuncu başına sınır. Kod tenant içinde benzersiz.
- KK2 Kupon verme (`issue`): CouponId istemci idempotency anahtarı; sunucu tekil kupon kodu üretir (rastgele, 12 karakter, tenant içinde benzersiz). Kısıtlı oyuncuya verilmez. Sınır aşımı reddedilir.
- KK3 Tek seferlik kullanım (`redeem`): koda göre; kullanılmış/iptal/süresi dolmuş kupon reddedilir; aynı RedeemRequestId tekrar = aynı sonuç. Kısıtlı oyuncu kullanamaz. Kullanımda değer tutarı SAKLANAN tutardır.
- KK4 Eşik üstü kampanya değeri (tesis eşiği 500 TRY karşılığı) dört göz: oluşturan ≠ onaylayan; onayda oyuncu kısıtı yeniden okunur. Onaysız kupon kullanılamaz.
- KK5 İptal (`void`) yalnız kullanılmamış kupon; sebep kodu zorunlu.
- KK6 Kasa/ledger etkisi: kullanımda `FreePlayRedeemedV1` (Money, TRY karşılığı, kupon, oyuncu, AuditContext) outbox ile Finance'e/denetime; nakit değil promosyon maliyetidir.
- KK7 DB: CHECK (tutar>0, durum IN), kupon kodu UNIQUE (tenant, code); kupon/kullanım append-only izleri; durum geçişleri yalnız Issued→Redeemed|Voided.
## Uçlar
`/api/v1/loyalty/promotions` (GET/POST) · `/promotions/{id}/coupons` (POST issue) · `/coupons/redeem` · `/coupons/{id}/void` · `/coupons/{id}/decide` · `GET /coupons`
