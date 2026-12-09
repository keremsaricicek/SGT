# İP 052 / 053 / 054 ve güvenlik bulguları (06.12.2026, dal faz0/proje-paketi)

Spec'ler: `specs/052-*`, `specs/053-*`, `specs/054-*`.

## 052 Muhasebe varsayılan eşleme + dönem açma
- Varsayılan eşleme kataloğu (`DefaultMappingCatalog`): yalnız standart hesaplar, vergi oranı yok. Uç yalnız **Pending öneri** üretir; **farklı bir kullanıcı** onaylar (dört göz atlanmaz).
- Askıdaki 4 kalem eşleme onayından sonra işlenir. Dönem yeniden açma: dört gözlü, denetimli (`period_reopenings`).
- Yeniden kapatma: yeni kilit nesli (`period_reclosures`), `period_balances` yenilenir; `IsClosed`/`check_period_open` son kapatma ile son onaylı açmayı karşılaştırır. Raporlar son nesli okur.

## 053 F&B
- A: Otelin reddettiği oda hesabı (`FbRoomChargeRejectedV1`) muhasebede `fb.room_charge` alacağını aynı tutarla kapatır (net sıfır, tek sefer).
- B: Kapalı adisyon **Comp** ödemesi için dört gözlü düzeltme (`fb.payment_corrections`); adisyon satırı DEĞİŞMEZ, ters kayıt ayrı tabloda. Onayda comp hakkı serbest kalır, `FbPaymentCorrectedV1` ile muhasebede negatif gider.
- Kapsam dışı: nakit iadesi (Finance çekmece akışı), oda hesabı düzeltmesi (otel tarafı zaten ters yazıyor; çifte ters kayıt olmasın).

## 054 Anonimleştirme ve imha (ADR-0010)
- Otel misafiri: dört gözlü talep, `ANON-<kimlik>`; kimlik/oyuncu bağı/folio kalır. `hotel.guests` tetikleyicisi yalnız bu değişime açık.
- İK personel: yalnız işten çıkmış; saklama süresi `HumanResources:AnonymizationRetentionYears` (boşsa reddedilir). Süre tabanı `max(iş sonu tarihi, sunucu kayıt zamanı)` (`terminated_recorded_at`); iş sonu tarihi çok eski (366 gün) veya gelecek olamaz.
- Aynı işlemde maskelenenler: işe alınan aday satırı (ad, iletişim), belge dosya adı + diskteki dosya (işlem sonrası silinir), performans yorumu, disiplin açıklaması, oyun yasağı nedeni. Tetikleyici carve-out'ları yalnız ilgili personel anonimleşmişse açık.
- **Bilerek kalanlar** (yasal saklama / değer kaydı, testle sabit): sözleşme, bordro (satır, avans, kesinti, tronc, koşu), devam, izin, mesai, nitelik, kart, aday aşama geçmişi, belge/performans/disiplin/yasak satırlarının kendisi, geçmiş denetim olayları.
- Asistan imha işi (`POST /api/v1/assistant/retention/run`, `assistant.history:destroy`): karar verilmiş `stay_requests.note` 24 ay (`Assistant:StayNoteRetentionMonths`) ve `tool_calls.arguments_digest` (`Assistant:ToolCallRetentionMonths`, boşsa kapalı; sahip onayı) maskelenir; partili, tekrar çalıştırma etkisiz, satır silinmez.

## Notlar
- Commit 549be9f yanlışlıkla başka ajanın `Sgt.DemoData` değişikliklerini içerdi (`git add -A`); itildi. Sonrası açık yol.
- Commit 1bfbc38 başka ajanın `ScreenCatalog` satırlarını (live.tables, live.drop) içerdi.
