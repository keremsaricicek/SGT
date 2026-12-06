# Spec 052: Muhasebe varsayılan eşleme tohumu, askı işleme, dönem yeniden açma

Modül: Accounting · Ürün: S Plus · Ekranlar: accounting.mapping, accounting.suspense, accounting.period

## Kabul kriterleri
- KK1: Tüm kaynak anahtarları için varsayılan hesap eşlemesi kodda katalogdur (vergi oranı yok; oran yapılandırılır). Katalogdaki her anahtar tüketici kataloğunda olmalı; kod standart hesap planında olmalı (testli).
- KK2: `POST /mappings/propose-defaults` (`accounting.mapping:propose`) yürürlükte eşlemesi/bekleyen önerisi olmayan anahtarlar için BEKLEYEN öneri açar (öneren = gerçek kullanıcı, gerekçe DEFAULT_MAPPING). `POST /mappings/approve-defaults` (`accounting.mapping:approve`) yalnız bu önerileri, öneren dışındaki kullanıcıyla onaylar (öneren onayı atlanır). Hesabı eksik/pasif anahtar listelenir; var olan eşlemeye dokunulmaz; tekrar etkisiz.
- KK3: Tohum sonrası `suspense/reprocess` açık kalemleri yevmiyeye çevirir; "Unmapped" kalem kalmaz.
- KK4: Dönem yeniden açma iki adımlı ve dört gözlüdür: `accounting.period:reopen` talep eder (gerekçe zorunlu, RequestId idempotent), `accounting.period:reopen_approve` (talep eden olamaz) onaylar/reddeder. Onayda dönemin hâlâ kapalı olduğu yeniden okunur.
- KK5: Onaylanan açma kaydı dönem kilidini silmez (kilit append-only kalır); dönem "etkin açık" sayılır: yevmiye yazılabilir, raporlar o ayı özetten değil canlı okur. DB tetikleyicisi buna uyar. Her adım audit/outbox olayı üretir.
- KK6: Açılmış dönem `close` ile tekrar kapatılır (`period_reclosures`, her açma bir kez; nesil artar); kapanışta o nesil için bakiye özeti yeniden üretilir, raporlar en son nesli okur. Etkin kapalı = kilit var ve yeniden kapatılmamış onaylı açma yok (DB tetikleyicisi dahil). Dönem yeniden açılabilir (tek bekleyen talep kuralı).
