# Spec 047: Rapor dışa aktarım ve arka plan iş (R4)

Modül: Reporting · Ürün: S Plus · Durum: Taslak (04.12.2026)
Ekran: report.export (run)

## Amaç
Kullanıcı bir raporu CSV, Excel (.xlsx) veya PDF olarak indirir. Büyük raporlar istek içinde üretilmez: arka plan iş olarak
üretilir, kullanıcı durumu izler ve hazır olunca indirir.

## Kabul kriterleri
- KK1: İstek `report.export:run` ve istenen raporun kendi yetkisini ister; tarih aralığı zorunludur (Spec 045 KK2); istek anahtarı (RequestId) idempotenttir.
- KK2: İstek 202 ile iş kimliği döner; iş Bekliyor → Çalışıyor → Tamamlandı/Başarısız ilerler; yalnız isteyen kullanıcı durumu görür ve indirir; başka tenant 404.
- KK3: Çıktı rapor tablosundan üretilir: tüm satırlar (en çok 100.000), sayfalama yok; fazlası Başarısız (açıklamalı).
- KK4: Biçimler port (`IReportRenderer`) + adaptörlerdir: CSV (UTF-8 BOM, `;` ayraç, formül enjeksiyonuna karşı metin hücreleri korunur),
  Excel (marka başlığı, yeşil #29A28F başlık satırı, sayısal hücreler), PDF (kurumsal başlık, #29A28F şerit, logo, sayfa numarası, Türkçe karakter).
- KK5: Dışa aktarım audit'e yazılır: istek ve indirme ayrı olay (kim, ne zaman, hangi rapor/filtre/biçim, terminal, gerekçe kodu); satır içeriği loga/audit'e girmez.
- KK6: İndirme dosya adı rapor kodu + tarih aralığıdır; içerik tipi biçime göredir.
- KK7: Arka plan işçisi tek tek iş alır (atomik alma, çift işleme yok); hata iş kaydına yazılır, işçi düşmez.
