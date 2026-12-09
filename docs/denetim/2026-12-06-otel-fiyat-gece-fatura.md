# Otel: fiyat planı, gece denetimi, fatura, folio bölme, tanım düzenleme (Spec 059-063)

Kapsam: yalnız sunucu (web ekranları ayrı ajan). Dal `faz0/proje-paketi`.

## Yapılanlar
- Fiyat planı + sezon (DB dışlama kısıtı), CTA/CTD/asgari gece, rezervasyon fiyatı anlık görüntü (`reservation_nights`, `total_amount`).
- Gece denetimi: tek idempotent komut, 100'lük partiler, no-show, sıralı gün, tekrar = kayıtlı sonuç.
- Fatura/makbuz: tenant+seri boşluksuz sayaç (aynı işlemde, DB tetikleyicisi), değiştirilemez kayıtlar, PDF'e hazır `GET /invoices/{id}`.
- Folio bölme (en fazla 4), kalem aktarımı, cari hesap + tahsilat (yalnız tahsilat muhasebeye: 102/120).
- Oda tipi/oda düzenleme, pasife alma kuralları.
- İzinler ScreenCatalog'da; OpenAPI yenilendi (Slot/Finance'in o anki çalışma uçları da dosyada).

## Kontrol listesi (para kodu)
Money/decimal, idempotency anahtarı, AuditContext+gerekçe, tenant kapsamı, append-only tetikleyiciler, ertelenmiş denge kısıtları, ters kayıt yolu: uygulandı.

## Sınırlar
Zamanlayıcı yok (denetim dışarıdan tetiklenir); fatura iptal/iade yok; cari nakit tahsilat yok (Finans vardiyası); aktarım tek adım; oda tipi fiyat/KDV değişmez (fiyat planıyla).

## Testler
Hotel.Tests 61, Hotel API+migration 26, Accounting 102, Architecture 8, Identity 45: yeşil.
