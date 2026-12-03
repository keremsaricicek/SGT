# Spec 025: Loyalty kuralları — kazanım/harcama, kademe, son kullanma

Modül: Loyalty · Ürün: S Plus · Durum: Kod tamam · Değer hareketi: **insan uzman finans onayı bekliyor**
Ekranlar: loyalty.rules (işlemler: propose, approve, run_expiry)
Kaynak: `docs/kararlar.md` 9b–9d (loyalty: puanla seviye, seviye ayrıcalıkları, puan süresi). Spec 008 KK1/KK4 kural kısmını genişletir.

## Amaç
Tesis, puan kurallarını (kazanım oranı, harcama sınırları, kademe eşikleri, son kullanma süresi) tek bir **kural seti** olarak tutar.
Kural seti değişikliği dört gözlüdür ve sürümlenir; son kullanma toplu işi deterministik ve idempotenttir.

## Kural seti (varsayılan)
- Kazanım: 100 TRY teorik kazanç = 1 puan (en çok 2 ondalık, > 0).
- Harcama: istek başına en az 1, en çok 100.000 puan.
- Kademe eşikleri (toplam kazanılan puan): Gümüş 1.000, Altın 5.000, Platin 20.000 (0 < Gümüş < Altın < Platin).
- Son kullanma: 0 ay = puan sona ermez (güvenli varsayılan; tesis dört gözle açar). En çok 120 ay.

## Kabul kriterleri
- KK1: `loyalty.rules:propose` yetkilisi yeni kural seti önerir; **başka** bir `loyalty.rules:approve` yetkilisi onaylar/reddeder.
  İstek anahtarı (`ProposalId`) idempotenttir (aynı içerik aynı sonuç, farklı içerik `DuplicateRequestMismatch`).
  Eski `PUT /rules/earning` ve `loyalty.rules:define` kaldırıldı (tek kişi kural değiştiremez).
- KK2: Onaylanan kural seti yeni **sürüm** olarak eklenir (silinmez/değişmez; DB tetikleyicisi). Geçerli kural = son sürüm.
  Öneri, verildiği sürüm artık geçerli değilse (araya başka sürüm girdiyse) onaylanamaz (`Loyalty.RuleProposalStale`).
- KK3: Doğrulama: oran > 0 ve en çok 2 ondalık; en az ≤ en çok harcama (en az ≥ 1); 0 < Gümüş < Altın < Platin; 0 ≤ ay ≤ 120.
- KK4: Rating puanı geçerli sürümün oranıyla hesaplanır; `LoyaltyChangedV1` detayı sürüm numarasını ve oranı taşır.
- KK5: Puanla comp isteği (Spec 008 KK6) harcama sınırlarına uyar (istekte ve onayda yeniden okunur).
- KK6: Kademe, toplam kazanılan puanın geçerli kademe eşiklerine göre hesabıdır (`IPlayerTierQuery`, özet). Son kullanma kademeyi düşürmez.
- KK7: Son kullanma toplu işi (`loyalty.rules:run_expiry`): verilen iş günü için, o günün başlangıcından `ay` kadar önce kazanılmış
  ve harcanmamış/süresi dolmamış puanı **Expired** (negatif) kaydıyla düşer. Harcamalar en eski puandan düşülmüş sayılır.
  Anahtar deterministiktir (tenant + gün); aynı gün ikinci çalıştırma etkisizdir (hesap başına bir Expired kaydı, DB kısmi UNIQUE).
  Parti parti (varsayılan 200 hesap) commit edilir; yarıda kesilen iş aynı gün yeniden çalıştırılınca kalanı tamamlar. Gelecek gün reddedilir.
  Süre 0 ay ise işlem yapmaz. Olay `AuditContext` ve süre/kesit tarihini taşır.
- KK8: Kural önerisi, onayı, reddi denetime düşer (önce/sonra değerleri).
- KK9: Kural önerisi ve sürümler silinmez; öneri yalnız Pending'den karar ile çıkar (DB tetikleyicisi); onaylayan ≠ öneren (DB CHECK).
- KK10: `loyalty.rules:view` yetkilisi geçerli kural setini (sürüm numarasıyla) görür.

## Dışı
Seviye ayrıcalıkları (ürün tarafı), ödül kataloğu, zamanlayıcı (iş şimdilik uç ile tetiklenir), puan→nakit.
