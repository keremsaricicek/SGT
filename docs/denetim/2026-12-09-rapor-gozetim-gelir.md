# 09.12.2026 Rapor, gözetim, gelir yönetimi (Spec 080–084)

- 080 Onay kutusu: Hotel, Accounting, HR, Loyalty, Audit, Reporting kaynakları (`SqlPendingApprovalSource`, yeni `ExtraColumn` / `{extra}`). GamingFloor'da dört göz talep türü yok, kaynak eklenmedi. Tournaments satırında bitiş talep zamanı kolonu olmadığından imleç `created_at` ile sıralanır.
- 081 Resmi rapor: ayar önerisi dört gözlü, varsayılan KAPALI; `cash-threshold`, `official-cash`. Vergi tabanı = nakit giriş (kural gelince güncellenir). Eşik üstü işlem en çok 5000 satır.
- 082 Gözetim olayları (Audit): açma, kanıt notu, dört göz kapatma, olay raporu; notlar/olaylar append-only tetikleyici, kapanan olay değişmez.
- 083 `hotel-revenue-mgmt`, `hotel-pickup`. Oda geliri net (vergi hariç).
- 084 Zamanlayıcı: `hotel.night_audit_settings`; BackgroundService dakikada bir; tek tetikte en çok 7 gün; sistem kullanıcısı Guid.Empty.
- Para kodu listesi: append-only/CHECK/tetikleyici, idempotency (RequestId/IncidentId/NoteId), dört göz farklı kullanıcı, paralel istek testleri, metin uzunluk sınırları, decimal + AwayFromZero. Denetçi çalıştırılmadı (istek üzerine).
