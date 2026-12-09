# Düzeltme: veri sağlığı bulguları (05.12.2026)

- Orta 1 (misafir belge): `ix_guests_tenant_id_document_index` zaten UNIQUE idi (kolon NOT NULL; kısmi gereksiz). Bulgu yanlış pozitif. Kanıt testi eklendi:
  ardışık ve paralel aynı belge = tek 201, kalanı 409 (`HotelDataIntegrityTests`).
- Orta 2: `ux_folio_reversals_one_pending` (kısmi UNIQUE, status = 'Pending') + `fk_folio_reversals_folio_entries_tenant_id_entry_id`. AddFolio yerinde düzenlendi (Down sırası düzeltildi). Paralel talep = tek 201, kalanı 409; SQL ile çift Pending ve olmayan kalem reddedilir.
- Orta 3: `lower(last_name|first_name) text_pattern_ops` ifade indeksleri, `LIKE` önek araması; (soyad, ad, kimlik) imleçli sayfa, `GuestPage{items,nextCursor,hasMore}`. Yanıt dizi yerine nesne oldu (Hotel henüz yayınlanmadı; web istemcisi güncellendi). Plan testi indeksi doğrular.
- Orta 4: ADR-0010 (anonimleştirme yolu, saklama, yedek). Asistan notu: en çok 200 karakter, arayüzde kişisel veri uyarısı.
- Düşük: vergi önerileri imleçli (`hasMoreProposals`); `ix_payroll_deferrals_tenant_id_employee_id`; 3 migration (ReportIndexes, OvertimeReportIndex, RatingFinishedAtIndex) CONCURRENTLY + suppressTransaction; saklama/yedek notu ADR-0010.
- Ek (güvenlik taraması): `HotelFolioChangedV1`'e `SourceCurrency/SourceAmount` (orijinal kalem birimi/tutarı); F&B kaynaklı ters kayıt `fb.room_charge` ile orijinal F&B satışının birim/tutarında yazılır (folio kuru çevirse bile). Testli.
- Snapshot'lar yeniden üretildi; `AddFolio.Designer.cs`/`PayrollDeferralsCancellations.Designer.cs` hedef modelleri eski kaldı (yalnız görsel). OpenAPI yeniden üretildi.
