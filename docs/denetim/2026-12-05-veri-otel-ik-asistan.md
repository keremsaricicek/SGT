# Veri sağlığı denetimi: otel, İK, asistan, indeks migration'ları (05.12.2026)

Karar: düzeltme gerekli. Salt okuma; test çalıştırılmadı.

## Yüksek
Yok.

## Orta
1. `InitialHotel.cs:184`: `guests.document_index` UNIQUE değil; aynı belgeyle çift misafir açılabilir.
2. `AddFolio.cs`: `folio_reversals`'ta aynı kalem için birden çok Pending talep açılabilir (kısmi UNIQUE yok); `entry_id` FK yok.
3. `HotelStore.Setup.cs:124`: `ILike` önek araması btree indeksini kullanmaz; `Take(50)` sessiz.
4. Hotel ve İK'da anonimleştirme yolu yok; Assistant `stay_requests.note` düz metin ve tetikleyici yüzünden değişmez.

## Düşük
- `HotelStore.Folio.cs:85`: `ListProposals` sessiz `Take(50)`.
- `payroll_deferrals`: `employee_id` indeksi yok.
- 3 indeks migration'ında `CONCURRENTLY` yok (`stock_movements` büyüyen tablo).
- `tool_calls` için saklama planı yok.
- Yeni tablolar için yedek/arşiv notu yok.

## Temiz
Folio tetikleyicileri, CHECK/UNIQUE, Down'lar, kişisel veri şifreleme, tenant filtresi, muhasebe idempotency.
