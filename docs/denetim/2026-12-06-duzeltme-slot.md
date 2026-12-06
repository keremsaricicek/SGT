# S Slot veri sağlığı düzeltmeleri (06.12.2026)

Kaynak: `2026-12-06-veri-slot.md`. Migration'lar yerinde düzenlendi (yayınlanmadı); Up→Down→Up (kısmi dahil) denendi.

| # | Bulgu | Düzeltme |
|---|---|---|
| 1 | CSV sınırsız/bellekte bölünür, satır uzunluğu 500 | 4 MiB bayt sınırı (`CsvTooLarge`), endpoint gövde sınırı 6 MiB, satır sayısı ön kontrolü, akışlı tırnaklı CSV okuyucu; reference>200/note>500 satır hatası (400); içe aktarma başında `ReadingsImportStarted` denetimi, yarıda kalsa da iz kalır |
| 1b | Uzunluk aşımı 500 | Tüm giriş yollarında (okuma, düzeltme, arıza, istek, makine tanımı) alan doğrulaması: `ReferenceTooLong`, `NoteTooLong`, `MachineFieldTooLong` |
| 2 | Performans sınırsız okuma | SQL `GROUP BY` (`SumReadingDeltas`, `SumAdjustments`; gün başına sorgu), 1000 kesmesi kalktı, `GetMany`; sonuç 20000 satırı aşarsa `ResultTooLarge` |
| 3 | Düzeltme listesi N+1 | `GetMany` ile tek sorgu |
| 4 | state_corrections serbest UPDATE | Tetikleyici (karar verilmiş kayıt değişmez, istek alanları değişmez, DELETE yasak) + CHECK (decision tutarlılığı, sayaçlar ≥ 0) |
| 5 | TRUNCATE / saklama | TRUNCATE tetikleyicisi (readings, adjustments, state_corrections); saklama/yedek/outbox temizliği notu ADR-0010 |
| 6 | Uyarı yarışı | Kısmi UNIQUE (tenant, makine, tür) WHERE acknowledged_at IS NULL; `ExistsOpen` ayrıntıya bakmaz |
| 7 | expires_at 0001-01-01 | Önce boş eklenir, `requested_at + 24 saat` ile doldurulur, sonra NOT NULL; Down gerekçeleri yazıldı |
| 8 | Virgüllü note | RFC 4180 tırnaklı alan (`""` kaçışı); kapanmayan tırnak satır hatası |

Notlar: Ara migration Designer dosyaları güncellenmedi (yalnız son Designer + snapshot nihai model); `has-pending-model-changes` temiz. Alert eklemede yarış kaybeden istek unique ihlali → 409 (`ConcurrencyConflictException`). Outbox temizlik işi hâlâ yok (ADR-0010'da not).
