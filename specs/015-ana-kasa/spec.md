# Spec 015: Ana kasa (vault) — nakit, plak, chip stoğu

Modül: Finance · Ürün: S Plus · Durum: Kod tamam, **insan uzman (teknik lider) finans onayı bekliyor**
Ekranlar: vault.stock (görme), vault.external (request, approve), vault.count (request, approve)
Kaynak: docs/kararlar.md "Kasa" ve "Oyuncu para/chip akışı" (9c).

> Anayasa III gereği bu modül `finans` etiketi alır; teknik lider onaylamadan ana dala birleşmez.

## Amaç
Casinonun ana kasası (kasa deposu) tesis başına tektir. Nakit (TRY/EUR/GBP/USD), plak ve chip stoğunu tutar.
Fiziksel değer her zaman bir **saklayıcıdan** çıkar ve bir saklayıcıya girer (ana kasa, kasiyer çekmecesi, tesis dışı);
"havada" değer yoktur. Ana kasa ↔ çekmece devri Spec 016'dadır.

## Kavramlar
- **Saklayıcı:** ana kasa (`Vault`), çekmece (`Drawer`, vardiyaya bağlı), tesis dışı (`External`: banka, tedarikçi, chip üreticisi).
- **Araç:** Nakit, Çip, Plak (+ para birimi). Stok araç ve para birimi bazında tutulur, asla negatif olamaz.
- **Ana kasa işlemi (`VaultOperation`):** istek → ikinci kişinin kararı. Onaylanınca değer defterine (`vault_ledger_entries`)
  para birimi bazında toplamı sıfır olan satırlar yazılır. Bakiye satırı bu defterin türevidir, aynı transaction'da güncellenir.
- **Tür:** DışGiriş (ExternalIn: bankadan nakit, chip/plak teslimi), DışÇıkış (ExternalOut: bankaya yatırma, iade),
  Sayım (Count), ÇekmeceyeVerme / ÇekmeceIade (Spec 016).
- **Politika (tesis ayarı, güvenli varsayılan):** işlem başına tavan (varsayılan TRY 5.000.000; EUR/GBP/USD 150.000) ve
  dış işlemde tek göz eşiği (varsayılan 0 = her dış işlem dört gözlü). Ayar kaynağı `IVaultPolicyProvider`; yönetim ekranı sonraki spec.

## Kabul kriterleri
- KK1: `vault.external:request` yetkilisi dış giriş/çıkış ister (araç, birim, tutar satırları + gerekçe notu). Tutarlar > 0, en çok
  2 ondalık, yalnızca TRY/EUR/GBP/USD; satır yoksa veya aynı (araç, birim) tekrar ederse reddedilir. Not zorunludur.
- KK2: Tek işlem tavanını aşan satır reddedilir (istekte ve onayda).
- KK3: `vault.external:approve` yetkilisi onaylar/reddeder. İsteyen onaylayamaz (dört göz, anayasa III). Onayda stok, tavan ve eşik
  yeniden okunur. Dış çıkışta stok yetmiyorsa onay reddedilir; stok negatif olamaz (veritabanı CHECK'i de korur).
- KK4: Eşik tesis ayarıyla yükseltilirse eşik altındaki dış işlem tek gözle tamamlanır; karar kaydı isteyenin kendisidir ve
  kayıtta "ikinci onay gerekmedi" işaretlenir. Eşik ve üstü her zaman dört gözlüdür.
- KK5: Sayım (`vault.count:request`): sayılan tutarlar girilir; ikinci kişi (`vault.count:approve`) onaylayınca sistem her araç/birim
  için beklenen, sayılan ve farkı kaydeder. Fark varsa not zorunludur. Sayım stoğu değiştirmez; fark DışGiriş/DışÇıkış ile
  (dört gözlü) düzeltilir.
- KK6: Her istek istemcinin ürettiği `RequestId` (idempotency) taşır. Aynı anahtar aynı içerikle gelirse ilk sonuç döner,
  farklı içerikle gelirse `DuplicateKeyMismatch`. Anahtar tesis başına benzersizdir (PK `(tenant_id, id)`).
- KK7: Kayıtlar değiştirilemez: defter, satırlar, sayım sonuçları UPDATE/DELETE'e kapalıdır (tetikleyici). İşlem başlığında onaydan
  sonra hiçbir alan değişmez; yalnız Pending'den karara geçerken durum ve karar alanları yazılır. Onaylı Count dışı işlemin
  en az bir defter satırı vardır; defter para birimi bazında dengelidir.
- KK8: `vault.stock:view` anlık stoğu ve işlem listesini (durum/tür filtreli, imleçli sayfa; filtre SQL'de) gösterir.
- KK9: İstek, onay ve red denetime düşer (`VaultOperationChangedV1`: Actor, Terminal, ReasonCode, CorrelationId, satırlar).
- KK10: Eşzamanlı iki onay aynı stoğu iki kez harcayamaz (bakiye satırı `xmin` ile çakışır → 409).

## Kapsam dışı
Kullanıcı başına günlük toplam limit, tesis ayarı yönetim ekranı, kripto/marker, masa (dealer) saklayıcısı, kasa kutusu.
