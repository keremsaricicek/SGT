# Spec 017: Oyuncu hesabı — nakit, plak, chip bakiyesi; buy-in, bozdurma, el sonucu, cash-out, discount

Modül: Finance · Ürün: S Plus · Durum: Kod tamam, **insan uzman (teknik lider) finans onayı bekliyor**
Ekranlar: account.player (görme), account.buyin (record), account.plaque (exchange), account.hand (record),
account.cashout (execute), account.discount (request, approve), account.reconciliation (görme)
Kaynak: docs/kararlar.md "Oyuncu para/chip akışı" (9c) ve "Kasa".

> Anayasa III gereği bu modül `finans` etiketi alır; teknik lider onaylamadan ana dala birleşmez.

## Amaç
Oyuncunun casinodaki değerini oyuncu başına tutmak: **Nakit**, **Plak**, **Chip** bakiyesi (para birimi bazında, asla negatif değil).
Akış: oyuncu kasaya para verir → hesabına chip/plak girer (buy-in) → masada plağı chip'e bozdurur → el sonuçları hesabı
artırır/azaltır (inspector girişi) → oyuncu kalkınca chip/plağını nakde çevirir (cash-out) ya da kaybettiyse onaylı oranda
discount (kayıp iadesi) alır. Kasa, hesap ve masa her an mutabık olmalıdır.

## Kavramlar
- **Saklayıcı (holder):** Player (oyuncu hesabı), Drawer (kasiyer çekmecesi, vardiyaya bağlı), Table (masa; `TableCode`), Outside
  (oyuncunun cebindeki nakit; tesis dışı), House (casino sonucu/discount hesabı; fiziksel değildir, eksiye düşebilir).
- **Defter (`player_ledger_entries`):** her işlem araç ve para birimi bazında toplamı sıfır olan satırlar yazar; append-only.
  Oyuncu bakiyesi bu defterin türevidir, aynı transaction'da güncellenir. Drawer satırları vardiya bakiyesine yansır
  (Spec 016 emanet satırlarıyla aynı mekanizma; kapanış sayımı ve özet dahil).
- **İşlem türleri** (her biri `RequestId` idempotency anahtarı taşır):
  BuyIn · PlaqueExchange · HandResult · CashOut · Discount.
- **Politika (tesis ayarı, güvenli varsayılan):** tek işlem tavanı (TRY 5.000.000; EUR/GBP/USD 150.000) ve discount tavanı
  = oyuncunun net kaybının **%30'u** (`IPlayerAccountPolicyProvider`; yönetim ekranı sonraki spec).
- **Net kayıp (discount tabanı):** iş gününde (BusinessCalendar, Asia/Famagusta) oyuncunun buy-in toplamı − chip/plak cash-out toplamı −
  hesapta kalan chip ve plak; negatifse 0. Para birimi bazındadır. Discount düşülmez; izin verilen toplam discount = oran × net kayıp,
  aynı gün verilmiş ve bekleyen discount toplamı bundan çıkarılır (kalan tavan).

## Kabul kriterleri
- KK1 **Buy-in** (`account.buyin:record`, açık vardiyanın sahibi kasiyer): tutar > 0, en çok 2 ondalık, TRY/EUR/GBP/USD, hedef araç
  Chips veya Plaque. Defter: Outside Cash −X, Drawer Cash +X, Drawer hedef −X, Player hedef +X. Çekmecede hedef araç yetmiyorsa reddedilir.
- KK2 **Plak bozdurma** (`account.plaque:exchange`, masa kodu zorunlu): Player Plaque −X, Player Chips +X, Table Plaque +X, Table Chips −X.
  Hesapta yeterli plak yoksa reddedilir.
- KK3 **El sonucu** (`account.hand:record`, inspector): masa kodu, para birimi ve işaretli tutar (≠ 0). Kazanç: Player Chips +W, Table Chips −W;
  kayıp tersi. Kayıp hesaptaki chip'i aşamaz. Çekmeceye dokunmaz.
- KK4 **Cash-out** (`account.cashout:execute`, vardiya sahibi kasiyer): araç Chips, Plaque veya Cash. Chip/plak çekmeceye döner,
  çekmeceden nakit çıkar (Drawer Cash −X, Outside Cash +X); Cash bakiyesinde House Cash +X. Çekmecede nakit yetmezse reddedilir.
- KK5 **Discount** (`account.discount:request` / `account.discount:approve`): her zaman dört gözlü; isteyen onaylayamaz. İstekte ve onayda
  tutar, kalan discount tavanını (tesis oranı, varsayılan %30 × net kayıp − verilmiş/bekleyen discount) aşamaz (aşarsa `AmountAboveCeiling`); not zorunlu. Onayda tavan, net kayıp
  ve oyuncu kısıtı yeniden okunur. Onaylanınca Player Cash +D, House Cash −D yazılır (nakit cash-out ile ödenir). Bekleyen discount
  tavanı tüketir (aynı kayıp için toplam discount %30'u aşamaz). Kullanılan oran ve net kayıp istekte saklanır ve olaya yazılır.
- KK6 **Kısıtlı oyuncu** (`IPlayerStatusQuery`, CasinoPlayer Contracts): değer veren işlemler (buy-in, plak bozdurma, el sonucu kazancı,
  discount talep ve onay) engellidir (`PlayerRestricted`). **İstisna:** mevcut bakiyeyi nakde çevirme (cash-out) ve el sonucu kaybı
  (zaten olmuş bir oyunun hesaba işlenmesi) serbesttir. Testli.
- KK7 **Tavan:** tek işlem tavanını aşan tutar reddedilir (tüm türlerde, istekte ve onayda).
- KK8 **İdempotency:** aynı `RequestId` aynı içerikle gelirse ilk sonuç döner (yeniden hesaplama yok), farklı içerikle
  `DuplicateKeyMismatch`. Anahtar tesis başına benzersizdir (PK `(tenant_id, id)`); her tür aynı tabloda tek anahtar uzayı kullanır.
- KK9 **Değiştirilemezlik:** defter ve işlem başlığı UPDATE/DELETE'e kapalıdır (tetikleyici); yalnız Pending discount, Pending'den
  karara geçerken durum ve karar alanları yazılabilir. Defter araç/para birimi bazında dengelidir; onaylı işlemin satırı vardır.
  Oyuncu bakiyesi negatif olamaz (CHECK). Eşzamanlı iki işlem aynı bakiyeyi iki kez harcayamaz (`xmin` → 409).
- KK10 **Mutabakat** (`account.reconciliation:view`): tarih aralıklı, tutarlı okuma (RepeatableRead). Araç ve para birimi bazında
  hesap (Player), kasa (Drawer), masa (Table), dış (Outside) ve House toplamları ile defter dengesi (fark = 0) döner;
  ayrıca anlık oyuncu bakiyeleri toplamı ve defterin Player toplamı karşılaştırılır.
- KK11 **Okuma:** `account.player:view` oyuncunun bakiyelerini ve işlem geçmişini (tür filtreli, imleçli sayfa, filtre SQL'de) gösterir.
- KK12 **Denetim:** her istek, onay, red `PlayerAccountChangedV1` olayı üretir (AuditContext: Actor, Terminal, ReasonCode,
  CorrelationId; oyuncu kimliği, tür, satırlar, kullanılan discount oranı). Olay özeti kişisel veri içermez.

## Kapsam dışı
Nakit (front money) yatırma, kullanıcı başına günlük toplam limit, tesis ayarı yönetim ekranı, masa envanteri (tepsi stoğu; Spec 007),
ortalama bahis/süre (Spec 007), kripto/marker, kasa kutusu, düzeltme/ters kayıt, büyük cash-out için ikinci onay eşiği.
Serbest metin alanlarına (not, masa kodu) kişisel veya sağlık verisi yazılmaz.
