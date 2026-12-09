# ADR-0010: Otel, İK ve Asistan verisi: anonimleştirme yolu, saklama ve yedek

- Tarih: 05.12.2026 · Durum: Kabul edildi (anonimleştirme uygulaması henüz kodlanmadı; yeni iş paketidir)

## Anonimleştirme / silme talebi (KVKK/GDPR) yolu
Kod yok; yol belirlenmiştir. Değer kayıtları (folio kalemleri, bordro kalemleri, yevmiye) append-only olduğundan SİLİNMEZ;
kişiyi tanıtan alanlar geri döndürülemez biçimde boşaltılır, tutar/tarih/kimlik kalır.
- **Otel `guests`:** ad, soyad, doğum tarihi, telefon, belge türü ve numarası (şifreli alanlar) ve `document_index` (blind index) anonim değerle
  değiştirilir (`ANON-<kısa kimlik>`); kimlik (`id`) ve `player_id` bağı kalır (rezervasyon/folio bütünlüğü). `document_index` benzersiz
  olduğundan anonim değer kimliğe bağlı üretilir. Güncelleme tek, denetimli bir komutla (dört göz, `ReasonCode`, audit olayı) yapılır ve
  tablodaki UPDATE koruması bu komut için açık bırakılan alanlarla sınırlıdır (ayrı migration).
- **İK `employees`:** kimlik/iletişim/IBAN alanları aynı yöntemle; bordro ve fazla mesai kalemleri personel kimliğiyle kalır (yasal saklama).
  Sözleşme/iş sonu tarihinden sonra yasal asgari süre (mevzuatla doğrulanacak; sahip kararı) dolmadan anonimleştirme yapılmaz.
- **Asistan `stay_requests.note`:** serbest metindir, kişisel/sağlık verisi girilmemelidir (arayüz uyarısı + en çok 200 karakter). Satır tetikleyici
  yüzünden değişmez; anonimleştirme gerekirse yalnız `note` alanını boşaltan, denetimli ve tetikleyicide açıkça izin verilen bir yol eklenir.
- **Asistan `tool_calls`:** parametrelerde oyuncu kimliği olabilir; oyuncu anonimleştirilince ilgili satırların parametreleri maskelenir.

## Saklama süresi
- `tool_calls` (asistan araç çağrısı günlüğü): **13 ay** sıcak saklama; sonra aylık bölüm bazında arşive taşınır/kesilir (satır silme değil, bölüm
  düşürme; denetim olayları Audit modülünde ayrıca durur). Süre sahip onayına tabidir; kodda sabit süre yok.
- Folio, folio düzeltme talepleri, vergi önerileri, bordro erteleme/iptal kayıtları: değer/denetim kanıtıdır; silinmez (ADR-0009 ile aynı ilke),
  yasal süre sonrası dönem bazlı soğuk depoya arşiv.
- `stay_requests`: karar verilmiş talepler 24 ay sonra anonimleştirilir (not boşaltılır).

## Yedek
Aşağıdaki şemalar günlük `pg_dump` kapsamındadır (docs/kurulum.md): `hotel` (`folios`, `folio_entries`, `folio_reversals`, `tax_rate_proposals`,
`unmatched_room_charges`, `service_bookings`), `hr` (`payroll_deferrals`, `payroll_item_cancellations`), `assistant` (`stay_requests`, `tool_calls`).
Bordro koşusu ve gece kapanışından (otel gece kalemleri) sonra ek yedek önerilir. Geri yükleme denemesi üç ayda bir yapılır.

## İndeks migration'ları
Büyüyen tablolarda (`stock_movements`, `tabs`, `overtime_requests`, `ratings`) sonradan eklenen indeksler `CREATE INDEX CONCURRENTLY IF NOT EXISTS`
ve `suppressTransaction: true` ile kurulur; yazmaları kilitlemez. Yarım kalan eşzamanlı derleme `INVALID` indeks bırakabilir:
`SELECT indexrelid::regclass FROM pg_index WHERE NOT indisvalid` ile bulunup silinir, migration yeniden çalıştırılır.

## Misafir arama
Ad/soyad araması `lower(kolon) text_pattern_ops` ifade indeksleriyle önek aramasıdır; imleçli sayfalar (soyad, ad, kimlik) ve `hasMore` döner.

## S Slot (06.12.2026)
- `slot.meter_readings`, `meter_adjustments`, `state_corrections`: değer/denetim kanıtıdır; UPDATE/DELETE/TRUNCATE tetikleyiciyle engellidir
  (`state_corrections` yalnız Pending→Approved/Rejected ilerler). Silinmez; yasal süre sonrası dönem (ay) bazlı soğuk depoya arşiv, süre sahip onayına tabidir.
- `meter_readings.note` / `state_corrections.note` serbest metindir: kişisel veri girilmemelidir (arayüz uyarısı; en çok 500 karakter).
- `alerts`: kayıt kalır; makine ve tür başına tek açık uyarı vardır, görüldü olarak işaretlenenler 24 ay sonra arşivlenebilir.
- Yedek: `slot` şeması günlük `pg_dump` kapsamındadır (docs/kurulum.md); toplu CSV içe aktarma sonrası ek yedek önerilir.
- `slot.outbox_messages` / `inbox_messages`: işlenmiş (`processed_at` dolu) satırlar 30 gün sonra temizlenir; dead-letter satırlar elle incelenene kadar kalır.
  Temizlik işi henüz yok (iş listesinde); o zamana dek tablolar büyür, `ix_outbox_messages_next_attempt_at` kısmi indeksi bekleyenleri hızlı tutar.
