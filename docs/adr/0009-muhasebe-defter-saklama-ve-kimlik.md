# ADR-0009: Muhasebe defteri: saklama, yedek, dönem özeti ve otomatik kayıt kimliği

- Tarih: 04.12.2026 · Durum: Kabul edildi

## Karar
- **Saklama:** `journals`, `journal_lines`, `period_locks`, `period_balances`, `suspense_items`, `fb_cash_receipts` kayıtları değer/denetim kanıtıdır;
  uygulama bunları silmez ve değiştirmez (DB tetikleyicileri zorlar). Teknik olarak süre dolsa da silme yoktur. Yasal asgari saklama süresi
  mali müşavir/mevzuat ile **doğrulanmalıdır** (sahip kararı bekler; kodda sabit süre yok). Süre dolunca arşivleme, dönem bazlı bölümleme +
  soğuk depoya taşıma ile yapılır, satır silme ile değil.
- **Yedek:** muhasebe şeması (`accounting`) ve Finance `fb_cash_receipts` günlük `pg_dump` kapsamındadır (docs/kurulum.md); dönem kapanışından
  hemen sonra ek bir yedek önerilir. `Security:AccountingIdKey` yedekten AYRI saklanır (kaybolursa yeni olaylar yeni kimlik alır; eski kayıtlar
  `source_event_id` ile zaten tekildir, bu yüzden çift kayıt oluşmaz).
- **Dönem özeti:** dönem kapanışında (aynı işlemde) hesap + para birimi bazında ayın NET hareketi `period_balances`'a yazılır (append-only).
  Mizan/bilanço açılış bakiyesini tamamen önce kalan kilitli aylar için özetten, açık aylar ve aralık için canlı satırlardan okur. Kapanışta
  `journals` tablosuna kısa süreli SHARE kilidi alınır (yazımlar bekler; kapanış nadirdir).
- **Yevmiye bütünlüğü:** satır yalnız başlığıyla aynı işlemde eklenebilir; yevmiye başına para birimi toplamı VE TRY karşılığı toplamı sıfırdır
  (yuvarlama farkı en büyük yabancı para satırının TRY karşılığına yazılır).
- **Kimlik:** otomatik yevmiye/askı/ters kayıt kimliği = `HMAC-SHA256(Security:AccountingIdKey, tenant|kaynak|sıra|amaç)`, UUID sürüm 8;
  elle yevmiye kimliği olarak reddedilir. Otomatik kaydın tekrar kararı (tenant, kaynak olay, sıra) UNIQUE indeksine dayanır; kimlik çakışması
  `IdConflict` nedeniyle askıya alınır.
- **Eşleme zamanı:** yürürlükteki eşleme kayıt anında uygulanır (gecikmiş olay güncel hesaplara yazılır); satırlar hesap kodunu saklar, geçmiş bozulmaz.
