# Spec 046: F&B, muhasebe ve İK raporları (R3)

Modül: Reporting · Ürün: S Plus · Durum: Taslak (04.12.2026)
Ekranlar: report.fnb, report.accounting, report.hr

## Amaç
F&B satış/stok, muhasebe özet ve İK özet raporları aynı rapor altyapısıyla (Spec 045) sunulur. İlgili modül Contracts sorgusu
yayımlayana dek kaynak bağlı değildir ve rapor "veri yok" döner; bağlama yalnız adaptör ekleyerek yapılır.

## Kabul kriterleri
- KK1: F&B raporu (`report.fnb:view`): gün/ürün bazında satış adedi ve tutarı, comp maliyeti, stok değeri (port: `IFbReportSource`).
- KK2: Muhasebe özet raporu (`report.accounting:view`): mizan özeti, gelir tablosu, departman kârlılığı satırları (port: `IAccountingReportSource`).
- KK3: İK raporu (`report.hr:view`): departman bazında kadro, devam, fazla mesai, bordro toplamı (port: `IHrReportSource`); kişi adı/TC içermez, yalnız toplamlar.
- KK4: Kaynak yoksa 200 ve `hasData=false`; sütunlar yine döner. Tarih aralığı, sayfalama, yetki ve tenant kuralları Spec 045 ile aynıdır.
- KK5: Rapor tanımları DI ile bulunur; kayıtlı olmayan kod 404.

## Kaynaklar (Aralık 2026)
F&B (`IFbReportQuery`: kapanan adisyon satışı, comp ödemesi, dönem sonu stok miktarı; maliyet verisi olmadığından stok değeri yok), Muhasebe (`IAccountingSummaryQuery`: mizan + gelir/gider) ve İK (`IHrReportQuery`: departman kadro/devam/mesai/bordro net) salt-okuma Contracts sorgularına bağlıdır.
