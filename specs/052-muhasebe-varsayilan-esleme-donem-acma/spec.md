# Spec 052: Muhasebe varsayılan eşleme tohumu, askı işleme, dönem yeniden açma

Modül: Accounting · Ürün: S Plus · Ekranlar: accounting.mapping, accounting.suspense, accounting.period

## Kabul kriterleri
- KK1: Tüm kaynak anahtarları için varsayılan hesap eşlemesi kodda katalogdur (vergi oranı yok; oran yapılandırılır). Katalogdaki her anahtar tüketici kataloğunda olmalı; kod standart hesap planında olmalı (testli).
- KK2: `POST /mappings/apply-defaults` (`accounting.mapping:approve`): yürürlükte eşlemesi ve bekleyen önerisi olmayan anahtarlara eşleme yazar. Dört göz: öneren "sistem" (sabit kimlik), onaylayan işlemi yapan kişi. Hesabı eksik/pasif anahtar atlanır ve listelenir. Var olan eşlemeye dokunmaz; tekrar çalıştırma etkisiz.
- KK3: Tohum sonrası `suspense/reprocess` açık kalemleri yevmiyeye çevirir; "Unmapped" kalem kalmaz.
- KK4: Dönem yeniden açma iki adımlı ve dört gözlüdür: `accounting.period:reopen` talep eder (gerekçe zorunlu, RequestId idempotent), `accounting.period:reopen_approve` (talep eden olamaz) onaylar/reddeder. Onayda dönemin hâlâ kapalı olduğu yeniden okunur.
- KK5: Onaylanan açma kaydı dönem kilidini silmez (kilit append-only kalır); dönem "etkin açık" sayılır: yevmiye yazılabilir, raporlar o ayı özetten değil canlı okur. DB tetikleyicisi buna uyar. Her adım audit/outbox olayı üretir.
- KK6: Açılmış dönem bu sürümde yeniden kapatılamaz (kapsam dışı; sonraki iş).
