# Loyalty: Spec 022 ve 025 teslim notu (2026-12-03, dal faz0/proje-paketi)

Değer kodu: `finans-denetci` ve `veri-sagligi-denetci` henüz çalışmadı (talimat gereği). İnsan (teknik lider) onayı bekler.

## Spec 022 — doğrudan comp
- Yetkiler (loyalty.comp): `give`, `policy_propose`, `policy_approve`; `approve` mevcut. Host rolü `give` alır (demo dahil).
- **Güvenli varsayılanlar (tesis ayarı, TRY):** tek işlem tavanı 5.000; onay eşiği 1.000 (üstü Pending + dört göz); kullanıcı başı günlük toplam 10.000.
  Ayar değişikliği dört gözlü (öner/onayla ayrı izin), DB CHECK: 0 < eşik ≤ tavan ≤ günlük.
- Kur: TRY dışı için satış kuru (temkinli); onayda yeniden okunur ve onay anı kuru/TRY karşılığı saklanır. Kur yoksa reddedilir.
- Cashback ve Cash: etkin olunca `CashCompGrantedV1` (Finance tüketimi ayrı iş), her adım `DirectCompChangedV1` (AuditContext + kur + TRY).
- Güvenlik taraması düzeltmeleri: günlük toplam Pending + etkini sayar, onayda talep gününe göre, comp kendini saymaz;
  (tenant, veren, gün) `pg_advisory_xact_lock` ile serileştirildi (paralel istek testi; kilitsiz hâlde başarısız olduğu doğrulandı).
- DB: direct_comps silinmez, yalnız Pending'den karar alanlarıyla çıkar; onaylayan ≠ veren CHECK.
- Bilinen sınır: onay anındaki kur değişikliği tavanı aşarsa onay reddedilir (comp Pending kalır, reddedilebilir).

## Spec 025 — loyalty kuralları
- Kural seti (kazanım oranı, harcama en az/en çok, kademe eşikleri, son kullanma ay) sürümlü ve değişmez; öneri → başka kişi onayı.
  Öneri verildikten sonra sürüm değiştiyse onay `RuleProposalStale`. İzinler: `loyalty.rules:propose|approve|run_expiry`.
- **Kırıcı değişiklik:** `PUT /api/v1/loyalty/rules/earning` ve `loyalty.rules:define` kaldırıldı (tek kişi kural değiştirebiliyordu);
  yerine `/rules`, `/rules/proposals`, `/rules/proposals/{id}/decision`, `/jobs/expire-points`. Eski `earning_rules` verisi migration ile sürüm 1'e taşındı.
  Henüz yayında istemci yok; web `gen:api` yeniden üretilmeli (kapsam dışı bırakıldı).
- Varsayılan: 100 TRY = 1 puan, harcama 1–100.000, kademe 1.000/5.000/20.000, son kullanma 0 (kapalı).
- Son kullanma işi: anahtar = hash(tenant, gün); hesap başına tek `Expired` kaydı (kısmi UNIQUE); parti 200; harcama en eskiden düşülmüş sayılır;
  kademe toplam kazanılana bağlı olduğundan düşmez. Zamanlayıcı yok: uç ile tetiklenir (ADR/iş paketi gerekebilir).
- Rating puan olayı detayı kural sürümü ve oranı taşır.

## Açık noktalar
- OpenAPI dosyası, paralel CasinoPlayer ajanının çalışma ağacındaki uçlarını da içerir (aynı çalışma ağacı); onun commit'inden sonra yeniden üretin.
- Eski comp/adjustment istek tabloları Terminal/ReasonCode kolonu taşımıyor (olayda var); ayrı iş.
