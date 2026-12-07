# Yazdırma, onay kutusu, kod listeleri, TITO (07.12.2026, dal faz0/proje-paketi)

Specler: 070 yazdırma, 071 onay kutusu, 072 kod listeleri, 073 TITO.

## Yapılanlar
- **Yazdırma (#15):** `IPdfRenderer` (BuildingBlocks) + PDFsharp 6.2.4 (MIT) + gömülü Liberation Sans (OFL); QuestPDF lisans nedeniyle seçilmedi. Vardiya fişi ve makbuz şablonu TR/EN. Üst sınırlar: 20 tablo, 5000 satır, 500 bin karakter; makbuz alan uzunlukları sınırlı.
- **Onay kutusu (#24):** `IPendingApprovalSource` sözleşmesi; her modül kendi tablosunu okur. Finance 11, Slot 5 tür. İzin süzgeci, `canDecide` (dört göz), imleç sayfalama, bozuk kaynak izolasyonu.
- **Kod listeleri (#25):** Configuration modülü; tanımla/düzenle/pasifleştir/aktifleştir, kod değişmez, 5 liste türü, olay `CodeListEntryChangedV1`.
- **TITO (#27):** Slot bilet yaşam döngüsü (bas, kasada bozdur, iptal, süre dolumu, mutabakat); nakit ödeme Finance `StaffPayout` (Kind=Tito) üzerinden, açık vardiya şart.
- **Yeniden adlandırma:** Slot `SessionView` -> `SlotSessionView`; OpenAPI yeniden üretildi, web üretilmiş tipe geçti.

## Güvenlik bulguları
- Orta 1 slip.pdf: kendi vardiyası veya `cage.summary:view` (aksi 403). Orta 2: makbuz alan sınırları + renderer tavanı.
- Yüksek (TITO basım): makine kaydı + para birimi eşleşmesi; elle basım ayrı izin `slot.tito:issue_manual`; bilet tutarı üst sınırı 100.000; doğrulama no UNIQUE; eşik (5.000) üstü bozdurma dört göz (`cage.tito:approve`, DB tetikleyicisi onaysız geçişi reddeder); basan kişi bozduramaz (domain + DB CHECK).

## Para kodu kontrol listesi
Money/decimal, tenant kapsamı, idempotency anahtarı, AuditContext, append-only/guard tetikleyicileri, xmin eşzamanlılık, deterministik ödeme kimliği (çift ödeme yok), olay outbox/inbox. Testler: Slot birim (72), TitoApiTests (3), ApprovalInboxApiTests, CodeListApiTests, PrintingApiTests.

## Sınırlar / sonraya
- Onay kutusu yalnız Finance + Slot; diğer modüller (Accounting, HR, Loyalty...) tek dosyada `SqlPendingApprovalSource` ile eklenir.
- Güvenilir cihaz kaynağından (ISlotDataSource) otomatik bilet basımı yok; elle yol izinle sınırlı.
- Eşik 5.000 varsayılan sabit; tesis ayarı ayrı iş.
- PDF yeniden basım audit kaydı yok.
- Ödemeye açılmış (RedeemPending) bilet geri alınamaz.
