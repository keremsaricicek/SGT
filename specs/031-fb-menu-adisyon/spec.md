# Spec 031: F&B menü, ürün, fiyat ve adisyon

Modül: FoodBeverage · Ürün: S Plus (lisans anahtarı `Product.SPlus`; ayrı ürün anahtarı sahibe ait karar) · Durum: Kod tamam · Değer hareketi: **insan uzman finans onayı bekliyor**
Ekranlar: fb.outlets, fb.menu, fb.tabs
Kaynak: `docs/kararlar.md` 9b ("F&B: tam POS + stok"; yerler: casino barı ve restoran, oda servisi yok).

## Amaç
Casino barı (salon içi, masaya/makineye servis) ve restoranda (adisyonlu masa servisi) menüden satış yapılır; adisyon açılır,
kalem eklenir, hatalı kalem dört gözle iptal edilir, hesap nakit / oyuncu comp / oda hesabı ile kapatılır.

## Kararlar
- Yerler: `CasinoBar` ve `Restaurant`. Oda servisi yoktur.
- Fiyat KDV dahil (brüt) girilir. Vergi alanı vardır ama kural yoktur: ürün başına yapılandırılabilir oran (varsayılan 0, 0–100, en çok 2 ondalık);
  sahip vergi kuralını söyleyene kadar yalnızca bilgi amaçlı `TaxAmount` hesaplanır (brüt × oran / (100 + oran), 2 hane, sıfırdan uzağa).
- Kalem, ekleme anındaki ad/fiyat/oran **anlık görüntüsünü** taşır; sonraki menü değişikliği açık adisyonu etkilemez.
- Adisyon tek para birimlidir (TRY/EUR/GBP/USD); kalemin para birimi adisyonunkiyle aynı olmalıdır.

## Kabul kriterleri
- KK1: `fb.outlets:define` yetkilisi yer tanımlar (kod tenant içinde benzersiz, ad, tür). `fb.outlets:view` listeler.
- KK2: `fb.menu:define` yetkilisi ürün tanımlar (ad, kategori, fiyat `Money`, vergi oranı) ve fiyat/oran değiştirir, ürünü pasife alır/açar.
  Fiyat > 0, en çok 2 ondalık, desteklenen para birimi. Her değişiklik `AuditContext` ile denetime düşer (önce/sonra).
- KK3: `fb.tabs:open` yetkilisi adisyon açar (yer, masa/makine etiketi, para birimi, isteğe bağlı oyuncu). `TabId` istemci idempotency anahtarıdır:
  aynı anahtar aynı içerikle aynı adisyonu döner, farklı içerikle `FoodBeverage.DuplicateRequestMismatch`.
- KK4: `fb.tabs:add_line` yetkilisi açık adisyona kalem ekler (1–999 adet); `LineId` idempotency anahtarıdır. Pasif ürün eklenemez. Kapalı adisyona kalem eklenemez.
- KK5: Kalem silinmez/değişmez (append-only). `fb.tabs:void_request` yetkilisi kalem iptali ister (gerekçe metni zorunlu); `fb.tabs:void_approve`
  yetkilisi **başka** bir kullanıcı olarak onaylar/reddeder. Onay, orijinale bağlı negatif ters kalem ekler; bir kalem en çok bir kez ters çevrilir,
  ters kalem tekrar iptal edilemez, bekleyen isteği olan kaleme ikinci istek açılamaz.
- KK6: `fb.tabs:assign` açık adisyonun yer/masa etiketini değiştirir; eski ve yeni değer denetime düşer.
- KK7: `fb.tabs:close` hesabı kapatır: ödemelerin toplamı adisyon toplamına (ters kalemler düşülmüş) **tam eşit** olmalıdır; para birimi adisyonunki.
  Ödeme türleri `Cash`, `Comp` (oyuncu kimliği zorunlu), `RoomCharge` (oda/folio referansı zorunlu). Bekleyen iptal isteği varken kapatılamaz.
  Aynı kapatma aynı ödemelerle tekrarlanırsa aynı sonuç döner; farklıysa `FoodBeverage.TabAlreadyClosed`.
- KK8: Adisyon listesi (yer/durum süzmeli, imleçli) ve ayrıntısı `fb.tabs:view` ile görülür. Her sorgu tenant kapsamlıdır.
- KK9: Her adım `FbTabChangedV1` ile denetime düşer (`Actor`, `Terminal`, `ReasonCode`, `CorrelationId`); olay kayıttan kurulur.
- KK10: Adisyon kalemleri, ters kayıtlar ve ödemeler DB'de UPDATE/DELETE'e kapalıdır (tetikleyici); iptal isteğinde yalnız karar alanları, Pending'den çıkarken yazılır.
  Adisyon başlığında kapandıktan sonra tutar/para birimi/yer dışında hiçbir şey değişmez (yer yalnız açıkken).

- KK11 (veri sağlığı): Kalem ve iptal isteği `Terminal`, `ReasonCode`, `CorrelationId` ile saklanır (istek ve karar için ayrı). Kapalı adisyona kalem/ödeme
  eklemek ve orijinalin tam eksi miktarı/aynı ürün ve fiyatı dışında ters kalem eklemek DB tetikleyicisiyle reddedilir. Fiyatlar KDV dahil (brüt) olduğundan denge brüt toplamla yapılır.

## Tasarım boşluğu (açık)
Kapalı adisyonun düzeltmesi için yol yoktur: kapanmış adisyonda yanlış kalem/ödeme ters kayıtla düzeltilemez. Sonraki iş: orijinal kapanışa bağlı, tek seferlik,
dört gözlü "kapanış düzeltmesi" (ters ödeme + ters kalem + ters stok düşümü, Finance ve Loyalty olaylarıyla). O zamana kadar hata yalnız yönetici/DB müdahalesiyle ve
audit kaydıyla giderilir.

## Dışı
Mutfak yazıcısı/ekranı, vergi kuralı, oda servisi, otel folio tüketimi (yalnız olay yayımlanır), sipariş saati/kurye.
