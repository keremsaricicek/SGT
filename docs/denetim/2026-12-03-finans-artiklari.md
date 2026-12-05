# Spec 019 finans artıkları (2026-12-03, dal faz0/proje-paketi)

Sonuç: Finance 140 birim testi, API/Architecture/Identity yeşil; build uyarısız; OpenAPI + web tipleri yenilendi. Migration'lar: CashCompPayment, DailySummaryIndex, VaultConsistencyIndex, FacilitySettings, RejectedHandResults (hepsi gerçek PostgreSQL'de testli; Down veri varsa durur).

1. Nakit comp ödemesi: `POST /cash-comps/{compId}/payment` (kasiyer, `cage.comp_payout:pay`), `/decision` (`:approve`), liste. Tür `CashCompPayout`, defter Drawer− / CompPayout+. Eşik (TRY karşılığı, varsayılan 25.000) altında anında, üstünde Pending→AwaitingApproval→Paid (isteyen onaylayamaz; red = Pending'e döner). Anahtar comp kimliği; tavan, kasiyer günlük limiti (500.000 TRY), kısıtlı oyuncu engeli, onayda yeniden okuma, ters kayıt yasak. DB: değer alanları değişmez, Paid değişmez, ödendi ⇒ çekmece işlemi (ertelenmiş tetikleyici).
2. Günlük özet: `DailyCageSummary.Flows` (opsiyonel, geriye uyumlu): hesap giriş/çıkış, discount, marker verilen/geri ödenen, kripto, nakit comp; RepeatableRead.
3. Ana kasa tutarlılığı: `GET /vault/consistency` (bakiye satırı ↔ defter toplamı, fark listesi). Tüm-zaman toplamı kısmi indeksli; ana kasa hacmi düşüktür.
4. Tesis ayarı: kapsamlar Vault, PlayerAccount, Marker, Crypto, CompPayout; `/settings/finance` (görüntü, öneri `settings.finance:propose`, onay `:approve`). Sürümlü, append-only, eskimiş öneri 409, doğrulama (tavan>0, yüzde 0–100, kur sapması vb.), tüm politika sağlayıcıları sabit varsayılana düşer. Olay `FacilitySettingChangedV1`.
5. `PlayerChipsChangedV1` (Kind=Hand) tüketicisi: RecordHandHandler'a bağlı (RequestId anahtar + inbox). İş kuralı reddi `rejected_hand_results` + `HandResultRejectedV1`; dead-letter yok.

Notlar: spec dosyası yoktu, `specs/019-finans-artiklari/spec.md` yazıldı. Paylaşılan çalışma ağacında `git add -A` GamingFloor'un yarım dosyalarını da ilk iki commit'e almış (içerik sağlam, derleniyor). Varsayılan nakit comp limitleri yer tutucudur (sahip onayı gerekir).
