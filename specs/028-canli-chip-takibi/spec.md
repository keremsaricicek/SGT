# Spec 028: Canlı chip takibi

Modül: GamingFloor · Ürün: S Plus · Durum: Taslak → uygulanıyor (03.12.2026)
Ekranlar: live.chip_tracking, live.table_session (açılış stoğu)

## Amaç
Masa başına oyuncuların önündeki chip ve oynanan miktar anlık izlenir; değişim her el sonu girişiyle (Spec 027) olur.

## Kabul kriterleri
- KK1: `live.table_session:open` isteğe bağlı açılış stoğu (≥ 0, 2 hane, masa para biriminde) alır; oturumla saklanır ve denetim ayrıntısına yazılır.
- KK2: `live.chip_tracking:view` masanın canlı görünümünü okur: açılış stoğu, oyuncular (koltuk, oyuncu no, başlangıç chip'i,
  önündeki chip, oynanan miktar = toplam bahis, el sayısı, son giriş zamanı) ve masanın göstergesel sonucu (oturumdaki el değişimlerinin ters işaretlisi).
- KK3: Görünüm her el sonu kaydıyla güncellenir (sorgu anlık okur; oyuncu önündeki chip değerleri kayıtla aynı işlemde yazılır).
- KK4: Masa chip stoğunun eksiye düşmemesi Finance'te uygulanır (docs/denetim/2026-12-03-duzeltme-015-018.md madde 2: `TableInsufficient`).
  GamingFloor yalnız göstergesel sonuç gösterir, stoğu uygulamaz.
- KK5: Sorgular kiracı kapsamlıdır; kişisel veri (ad, belge) dönmez.

## Kapsam dışı
Masa stoğunun otoritatif tutulması (Finance), fill/credit, drop.
