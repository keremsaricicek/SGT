# 2026-12-06 slot jackpot / NEXIO / sayım / oturum (yapım listesi #4 #5 #6 #26)

Spec 064–067. Sunucu tamam; web ekranları ayrı ajanda. Denetçi çalıştırılmadı (sahip kararı).

## Para kodu kontrol listesi (kendi uygulamam)
- Append-only/DB: drop_counts, source_ingests tetikleyicili; handpays, drop_count_reversals, slot_sessions kontrollü geçiş tetikleyicili; silme yok; gerçek PostgreSQL testli.
- CHECK: tutar > 0, oran 0–100, durum/tür/para birimi, kaydeden ≠ onaylayan, karar tutarlılığı. PK (tenant_id, id).
- Idempotency: handpayId, countId, reversalId, sessionId, referans; tekrar aynı sonuç, farklı içerik 409. Saklanan tutar dönülür.
- Dört göz: handpay onayı ve sayım ters kaydı (oluşturma ve onayda ikinci kişi).
- decimal + açık MidpointRounding; double yok. Listeler SQL'de süzülür, `Take` öncesi.
- Olaylar AuditContext taşır; kasa nakdi yalnız Finance vardiya/çekmece yolundan (ledger dengeli, çekmece yetmezse red).
- Eşzamanlılık: xmin sürümü (handpay, ters kayıt, oturum); açık oturum/ters kayıt kısmi UNIQUE.
## Bilinen sınırlar
- Vergi oranı kayıt başınadır; tesis varsayılanı/dört gözlü ayar ekranı yok. Sayım eşiği sabit güvenli varsayılan.
- Handpay ledger karşı hesabı mevcut `StaffPayout` hesabıdır (tablo `staff_payouts` Kind=Handpay); muhasebe eşlemesi ayrı hesap isterse sonraki iş.
- Kısıtlı oyuncuya handpay ödemesi bilerek engellenmez (kazanılmış jackpot); kart takma engellenir.
- Slot sayımı Finance ana kasa/vault kaydı üretmez (olay hazır). Slot oturumu S Slot makine kaydı ve güncel sayaç gerektirir.
## Web için uçlar
Slot: GET/POST `/slot/handpays`, POST `/slot/handpays/{id}/decide`; GET/POST `/slot/drop-counts`, POST `/slot/drop-counts/{id}/reversals`, GET `/slot/drop-count-reversals`, POST `/slot/drop-count-reversals/{id}/decide`; POST `/slot/sessions/card-in`, POST `/slot/sessions/{id}/card-out`, GET `/slot/sessions`; GET/POST `/slot/integration/vendor-mappings`, POST `/slot/integration/ingest`. Finance: GET `/handpay-payouts`, POST `/handpay-payouts/{id}/pay`. Ekranlar: slot.jackpot, slot.drop_count, slot.sessions, slot.integration, cage.handpay.
