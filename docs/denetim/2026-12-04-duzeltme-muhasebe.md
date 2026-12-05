# Düzeltme: Accounting + Finance fb_cash (finans + veri denetimi, 04.12.2026)

Kaynak: `2026-12-04-denetim-finans-muhasebe.md` (F1-F8), `2026-12-04-denetim-veri-muhasebe.md` (V1-V7). Her bulgu için önce başarısız test yazıldı.

| Bulgu | Düzeltme | Test |
|---|---|---|
| F1/V2 TRY denge | `Journal.BalanceTry`: yuvarlama farkı en büyük yabancı para satırının TRY karşılığına yazılır (yevmiye başına TRY toplamı 0); DB `check_journal_balanced` TRY toplamını da denetler; mizan `TryTotal`, bilanço `IsBalancedTry` | `TryBalanceTests`, `Eur_journal_with_rounding...`, `Database_blocks_late_lines...` |
| F2 kimlik kaçırma | `DeterministicIds`: anahtarlı HMAC (`Security:AccountingIdKey`), UUID sürüm 8; elle kimlik reddi (`ReservedId`); AutoPoster tekrar kararı (tenant, kaynak olay, sıra) UNIQUE'e dayanır; kimlik çakışması `IdConflict` askısı; ters kayıtta aynı kural | `IdentityHijackTests` |
| F3 desteklenmeyen para birimi | Attempt başında doğrulama, `UnsupportedCurrency` askısı; `ck_suspense_items_currency` 3 harfli kod, bozuk değer `XXX` | `Unsupported_currency...` (birim + API) |
| F4 askı sırası | Reprocess imleçli (`Cursor`/`NextCursor`), çözülemeyenler sırayı bloke etmez | `SuspenseFlowTests` |
| F5 sızıntı | Önce `Resolve`, sonra `Store`; başarısızsa yevmiye kurulur ama saklanmaz | `A_failed_resolve_never_leaks...` |
| F6 poison olay | `FbCashReceivedConsumer` ön doğrulama: bozuk para birimi/tutar `Rejected` (vardiya olmasa da) | `Malformed_event...` |
| F7 PaymentId | Accounting `FbCashPostingConsumer` kaynak kimliği = PaymentId | `Same_fb_payment...` |
| F8 gecikmiş olay | Karar: kayıt anındaki yürürlükteki eşleme (kodda ve ADR-0009'da yazılı) | `Late_event...` |
| V1 rapor hızı | `period_balances` (append-only, kapanışta aynı işlemde üretilir, SHARE kilidi) + `ReportReader` özet+canlı aralıklar + kapsayıcı indeks | `Period_close_writes_...` (raporlar kapanış öncesi/sonrası birebir aynı) |
| V3 geç satır | `journal_lines` BEFORE INSERT: başlık aynı işlemde (`created_tx xid8`) değilse reddet | `Database_blocks_late_lines...` |
| V4 Down | Veri varsa RAISE (journals/period_locks/period_balances/suspense) | `AccountingMigrationDataGuardTests` |
| V5 xmin | `fb_cash_receipts` xmin belirteci; çakışma `ConcurrencyConflictException` (409) | `Concurrent_apply_loses...` |
| V6 doğum günü | `IBirthdayJournal.Between`: tek aralık sorgusu | `KK3_upcoming...` (RangeCalls = 1) |
| V7 saklama/yedek | `docs/adr/0009-muhasebe-defter-saklama-ve-kimlik.md` (yasal süre sahibe/mali müşavire açık) | - |

Yan etkiler: migration'lar yerinde düzenlendi (Accounting InitialAccounting, Finance FbCashReceipts; Up→Down→Up PostgreSQL 16'da denendi);
yeni yapılandırma `Security:AccountingIdKey` (Development, `.env.example`, compose, demo.sh, kurulum.md, test fabrikası); Accounting
`ReprocessRequest` şeması entegrasyonunkiyle çakıştığı için `ReprocessSuspenseRequest` yapıldı; OpenAPI + `schema.d.ts` yeniden üretildi.
Bilinen sınır: dönem kapanışı `journals` için kısa SHARE kilidi alır (kapanış nadir).
