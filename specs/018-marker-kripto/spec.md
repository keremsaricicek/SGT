# Spec 018: Marker (kredi) ve kripto kaydı

Modül: Finance · Ürün: S Plus · Durum: Kod tamam, **insan uzman (teknik lider) finans onayı bekliyor**
Ekranlar: marker.issue (request, approve), marker.repayment (record), marker.follow (görme), crypto.purchase (request, approve; görme)
Kaynak: docs/kararlar.md "Kasa" ve "Oyuncu para/chip akışı" (9c): "Marker ve kripto: kasa yürütür, müdürler onaylar."

> Anayasa III gereği bu modül `finans` etiketi alır; teknik lider onaylamadan ana dala birleşmez.

## Amaç
**Marker:** oyuncuya vadeli kredi (chip) verilir, geri ödemesi (nakit veya chip) takip edilir. **Kripto:** oyuncu kripto ile
(aracı ödeme servisi üzerinden) para öder; kasa kaydı açar, müdür onaylayınca oyuncunun hesabına chip/plak girer.
İkisi de kasa (kasiyer, açık vardiya) tarafından başlatılır, müdür dört gözle onaylar. Chip/plak hareketi Spec 017 oyuncu
hesabı defterine yazılır (kasa ↔ hesap mutabakatı tutar).

## Kavramlar
- **Marker (`markers`):** oyuncu, para birimi, anapara, vade (iş günü tarihi), gerekçe notu, isteyen vardiya. Durum: Pending → Approved | Rejected.
  Onaylı marker'ın **kalan borcu** = anapara − geri ödemeler. Kalan 0 ise Settled. Vadesi geçmiş ve kalanı olan marker Overdue
  (okuma anında hesaplanır; ayrı iş yok). Geri ödemeler `marker_repayments` (append-only) satırlarıdır.
- **Marker politikası (tesis ayarı, güvenli varsayılan):** tek marker tavanı (TRY 2.000.000; EUR/GBP/USD 60.000), en uzun vade 60 gün
  (`IMarkerPolicyProvider`; yönetim ekranı sonraki spec).
- **Kripto alımı (`crypto_purchases`):** ağ (BTC, ETH, USDT-TRC20, USDT-ERC20, USDC-ERC20, LTC), işlem (tx) referansı, kripto miktarı
  (en çok 8 ondalık), kur (1 birim kriptonun para birimi karşılığı), para birimi, karşılık tutarı = miktar × kur (2 hane, aşağı yuvarlama),
  TRY karşılığı (kur tablosundan; TRY ise aynı tutar), hedef araç (Chips/Plaque). Durum: Pending → Approved | Rejected.
- **Defter:** Spec 017 `player_ledger_entries`. Yeni işlem türleri: MarkerIssue, MarkerRepayment, CryptoPurchase (hepsi vardiyalı).

## Kabul kriterleri
- KK1 **Marker isteği** (`marker.issue:request`, açık vardiyanın sahibi kasiyer): tutar > 0 (2 ondalık), TRY/EUR/GBP/USD, tavanı aşamaz,
  not zorunlu, vade yarından en çok 60 gün sonrasına. Çekmecede yeterli chip yoksa reddedilir. Kısıtlı oyuncuya istek açılamaz (`PlayerRestricted`).
  Henüz defter yazılmaz.
- KK2 **Marker kararı** (`marker.issue:approve`): isteyen onaylayamaz (`FourEyes`). Onayda oyuncu kısıtı, tavan, vade (geçmemiş) ve
  vardiya/çekmece chip'i yeniden okunur. Onay: Drawer Chips −X, Player Chips +X; marker açılır. Red serbesttir, defter yazmaz.
  Kısıt: onayda kısıtlıysa `PlayerRestricted`.
- KK3 **Geri ödeme** (`marker.repayment:record`, açık vardiyanın sahibi kasiyer; onay gerekmez): araç Cash (Outside Cash −X, Drawer Cash +X)
  veya Chips (Player Chips −X, Drawer Chips +X; hesapta yoksa `AccountInsufficient`). Tutar kalan borcu aşamaz
  (`RepaymentExceedsOutstanding`); kısmi ödeme serbest. Marker onaylı değilse `MarkerNotOpen`.
- KK4 **Kısıtlı oyuncu istisnası:** geri ödeme kısıtlı oyuncuda **serbesttir** (borç kapatmak değer vermez); marker isteği ve onayı engellidir. Testli.
- KK5 **Kripto isteği** (`crypto.purchase:request`, kasiyer, açık vardiya): ağ listede, referans zorunlu (en çok 100 karakter),
  miktar ve kur > 0, karşılık tutarı ≥ 0,01 ve tavanı (TRY 5.000.000; EUR/GBP/USD 150.000) aşmaz, hedef araç Chips/Plaque, kısıtlı oyuncu engelli.
  Aynı `(tenant, ağ, referans)` ikinci kez kaydedilemez (`DuplicateCryptoReference`; veritabanında kısmi UNIQUE
  `(tenant_id, network, tx_reference) WHERE tx_reference IS NOT NULL`, eşzamanlı çakışma 409).
  Kur tablosunda para birimi yoksa `RateUnavailable`. Reddedilen kaydın referansı da yeniden kullanılamaz (tx tek kayıt).
- KK6 **Kripto kararı** (`crypto.purchase:approve`): dört göz; onayda kısıt, tavan, vardiya/çekmece, TRY karşılığı (kur) yeniden okunur ve
  onay anındaki TRY karşılığı saklanır. Onay: Drawer hedef −X, Player hedef +X. Kripto akışı net kayıp (discount tabanı) hesabında **buy-in sayılır**;
  marker chip'i sayılmaz (kredidir, buy-in değil; discount tabanını şişirmez).
- KK7 **İdempotency:** `RequestId` (marker, kripto, geri ödeme) tesis başına benzersizdir (kendi tablosunda PK `(tenant_id, id)`);
  aynı içerikle tekrar ilk sonucu döner (saklanan tutar), farklı içerikle `DuplicateKeyMismatch`.
- KK8 **Değiştirilemezlik:** marker ve kripto başlığı yalnız Pending'den karara geçerken durum/karar alanları yazılabilir; marker'da karardan sonra
  yalnız `repaid_amount` artar ve `repayments_count` bir artar (tetikleyici). Geri ödeme satırı append-only. CHECK: tutar > 0, para birimi,
  durum, `repaid_amount` 0..anapara, dört göz (`decided_by <> requested_by`). Eşzamanlı iki geri ödeme aynı borcu aşamaz (`xmin` → 409).
- KK9 **Okuma:** `marker.follow:view` marker'ları (oyuncu, durum: Pending/Open/Overdue/Settled/Rejected filtreli, imleçli sayfa, filtre SQL'de;
  kalan borç ve vade gecikmesi); `crypto.purchase:view` kripto kayıtlarını (oyuncu, durum filtreli, imleçli).
- KK10 **Denetim:** her istek, onay, red, geri ödeme `MarkerChangedV1` / `CryptoPurchaseChangedV1` üretir (AuditContext: Actor, Terminal,
  ReasonCode, CorrelationId; oyuncu kimliği, tutar, vade, kalan borç; kriptoda ağ, referans, kur, TRY karşılığı). Chip hareketi ayrıca
  `PlayerAccountChangedV1` yazar. Olay özeti kişisel veri içermez.

## Kapsam dışı
**Tahsil edilemeyen marker silme (write-off)**, vade uzatma, marker faizi/komisyonu, oyuncu başına toplam kredi limiti, kripto ile kazanç
ödemesi (cash-out), kripto cüzdanı/aracı servis entegrasyonu (tx doğrulama), kripto iade, tesis ayarı yönetim ekranı, günlük kasa özeti entegrasyonu.
Serbest metin alanlarına (not) kişisel veya sağlık verisi yazılmaz.
