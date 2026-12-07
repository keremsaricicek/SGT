# Spec 062: Folio bölme, kalem aktarımı, cari hesap

Modül: Hotel (Accounting yalnız olay tüketicisi)

## Kabul kriterleri
- KK1: Rezervasyon başına en fazla 4 pencere (folio); ek pencere etiketli; harcama/ödeme `FolioId` ile hedeflenir; çıkışta tüm pencereler kapanır, her biri dengeli olmalıdır.
- KK2: Kalem aktarımı tek adımlı, audit'li, idempotent: kaynakta karşı kalem, hedefte aktarılan kalem; kalem bir kez aktarılır, düzeltilemez.
- KK3: Cari hesap (şirket): kod tekil, para birimi folio ile aynı; folio bakiyesi cariye aktarılır (folio sıfırlanır, cari borç artar).
- KK4: Cari tahsilat yalnız kart/havale, bakiyeyi aşamaz; yalnız tahsilat muhasebe olayı üretir (102/120); aktarım yevmiye üretmez.
- KK5: Cari bakiye = kayıtların toplamı (ertelenmiş DB tetikleyicisi).
- Kapsam dışı: nakit tahsilat (Finans vardiyası), cari ekstre/yaşlandırma.
