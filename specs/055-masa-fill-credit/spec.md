# Spec 055: Masa fill / credit

Modül: Finance (+ GamingFloor sözleşmesi) · Ürün: S Plus · Ekran: `live.chips` (request, approve) · Yapım listesi #1

## Amaç
Masaya chip/plak doldurma (fill) ve masadan iade (credit) talep edilir, ikinci kişi onaylar; onayda ana kasa ile masa defteri birlikte hareket eder.

## Kabul kriterleri
- KK1: Fill ana kasadan masaya, credit masadan ana kasaya; yalnız chip/plak, masa para biriminde, tutar > 0 ve 2 haneli, tek işlem tavanı altında.
- KK2: Her zaman dört göz: ikinci kişi farklı kullanıcı; onayda masa (var, aktif, açık), kasa stoğu, tavan ve (credit) masa defter stoğu yeniden okunur.
- KK3: Defter dengeli (para birimi + araç bazında toplam 0), append-only; masa satırı `Table` hesabı + masa kodu. Masa defter stoğu = fill − credit, eksiye düşemez (uygulama + DB tetikleyici + eşzamanlılık).
- KK4: RequestId idempotency anahtarı: aynı istek aynı kaydı döner, farklı içerik 409. Not zorunlu.
- KK5: Her adım (istek/onay/red) `VaultOperationChangedV1` ile Actor/Terminal/ReasonCode/CorrelationId + masa kodu taşıyarak denetime düşer.
- KK6: Uçlar `/api/v1/table-ops/{fills,credits,movements,stock}`; tüm sorgular kiracı kapsamlı, liste imleçli.

## Kapsam dışı
Oyuncu hesabındaki el sonucu stoğu (PlayerAccount) bu defterle birleştirilmedi; Accounting otomatik kaydı yok.
