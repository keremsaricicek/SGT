# Veri sağlığı denetimi: Accounting, Finance fb_cash, Identity UserNameQuery, CasinoPlayer host (04.12.2026)

Karar: Düzeltme gerekli. Testler çalıştırılmadı (yalnız kod okuma).

## Yüksek
1. Accounting.Infrastructure/Persistence/AccountingStore.cs:480-510 (ReportReader.Balances): her mizan/bilanço çağrısı tenant'ın tüm defterini (tarih <= to) tarar; açılış bakiyesi her seferinde tüm geçmişten toplanır. Defter büyüdükçe doğrusal yavaşlar, RepeatableRead işlem uzun açık kalır. Öneri: dönem kilidi anında hesap/para birimi bazında dönem sonu bakiye özeti tablosu (append-only), açılış buradan; yalnız son kapanıştan sonraki yevmiyeler taranır. Ek: journal_lines için (tenant_id, account_code, currency) INCLUDE (amount, try_amount) kapsayıcı indeks (migration satır 281-284, CONCURRENTLY).

## Orta
2. Migration 20261204023108_InitialAccounting.cs:545-558: denge yalnız para birimi bazında; yevmiye başına SUM(try_amount)=0 denetlenmiyor, TRY mizanı dengesiz kayıt kabul edebilir. Öneri: try_amount toplamı için ek kontrol veya yuvarlama farkı satırı kuralı.
3. Aynı dosya 407-412, 556-558: journal_lines'a sonradan (ayrı işlemde) dengeli çift satır eklenebilir; satır INSERT'inde kapalı dönem veya "yevmiye zaten var" denetimi yok. Kapalı döneme/eski yevmiyeye satır sızabilir. Öneri: journal_lines BEFORE INSERT tetikleyicisi: başlık aynı işlemde yazılmamışsa (xmin = txid) reddet.
4. Aynı dosya 592-657 (Down): defter verisi varken tabloları siler (tetikleyiciler önce düşer). Finance fb_cash Down'ındaki gibi "veri varsa reddet" korumasi yok. Öneri: journals/period_locks doluysa RAISE EXCEPTION.
5. Finance.Infrastructure/Persistence/FbCashStore.cs:31-48 (MarkApplied): xmin/eşzamanlılık belirteci yok; iki eşzamanlı uygulamada ikincisi tetikleyici istisnasıyla 500 olur (409 değil). Öneri: yakalayıp tekrar oku/409.

## Düşük
6. CasinoPlayer.Application/Birthdays/BirthdayHandlers.cs ~84-90: gün başına bir sorgu (en çok 31 sorgu + her biri için bildirim sorgusu). Tek aralık sorgusu önerilir.
7. Yeni tablolar (journals, journal_lines, fb_cash_receipts, suspense) için saklama/arşiv ve yedek kapsamı notu yok; mevzuat saklama süresi ADR'ye yazılmalı.

## Temiz bulunanlar
Accounting: PK (tenant_id,id), bileşik FK, append-only tetikleyiciler, ters kayıt/dönem kilidi/askı/dört göz DB korumaları, numeric(18,2)+para birimi, timestamptz, ham SQL parametreli (NextNumber), tüm repo sorguları tenant filtreli, sayfalı listeler indeksli. fb_cash: NOT NULL/CHECK, PK (tenant,payment_id), tek yönlü tetikleyici, ertelenmiş çekmece işlemi denetimi, Down korumalı. Identity UserNameQuery: tenant filtreli, yalnız görünen ad, PK (tenant,user_id) kullanılır. Host ucu: tenant kapsamlı, izinli (player.host:view), kişisel veri sızıntısı yok.
