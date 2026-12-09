# Spec 016: Kasiyer devri — ana kasa ↔ çekmece (dört gözlü devir/sayım)

Modül: Finance · Ürün: S Plus · Durum: Kod tamam, **insan uzman (teknik lider) finans onayı bekliyor**
Ekran: vault.transfer (request, approve) · Bağımlılık: Spec 006 (vardiya), Spec 015 (ana kasa)

> Anayasa III gereği bu modül `finans` etiketi alır; teknik lider onaylamadan ana dala birleşmez.

## Amaç
Kasiyer vardiyası boyunca çekmecesini ana kasadan doldurur (ÇekmeceyeVerme) veya fazlasını ana kasaya geri verir
(ÇekmeceIade). Devir iki kişinin imzasıyla olur; teslim eden ve teslim alan farklı kullanıcıdır ve değer her an tam bir saklayıcıdadır.

## Kabul kriterleri
- KK1: `vault.transfer:request` yetkilisi, açık bir vardiya için ÇekmeceyeVerme veya ÇekmeceIade ister (araç/birim/tutar satırları,
  not zorunlu). Kapalı veya başka tesisin vardiyası reddedilir. Doğrulama kuralları Spec 015 KK1–KK2 ile aynıdır.
- KK2: İstek anında kaynak saklayıcıda yeterli stok olmalıdır (verme: ana kasa; iade: çekmece beklenen bakiyesi).
- KK3: `vault.transfer:approve` yetkilisi onaylar/reddeder; isteyen onaylayamaz. Devir her zaman dört gözlüdür (eşik tek göz
  yaratmaz). Onayda vardiyanın açıklığı, ana kasa stoğu, çekmece bakiyesi ve tavan yeniden okunur.
- KK4: Onayda tek transaction'da iki taraf birden yazılır: ana kasa defteri ve çekmece (vardiya bakiyesi). Verme: ana kasa −,
  çekmece +; iade: çekmece −, ana kasa +. Para birimi bazında toplam sıfırdır. Vardiya beklenen bakiyesi (KK10 Spec 006) ve
  kapanış sayımı bu hareketleri içerir.
- KK5: Red durumunda hiçbir bakiye değişmez; karar ve gerekçe denetime düşer.
- KK6: Çekmece iadede çekmece bakiyesini eksiye düşüremez; eşzamanlı oyuncu işlemi ile aynı bakiyeyi iki kez harcayamaz
  (vardiya satırı `xmin` ile çakışır → 409).
- KK7: Onaydan sonra vardiya kapanmışsa (isteğin onayı) `ShiftClosed` ile reddedilir; bekleyen istek açık kalır ve reddedilebilir.
- KK8: Aynı `RequestId` ile tekrar istek yeni devir üretmez (Spec 015 KK6). Aynı işlemin ikinci onayı `AlreadyDecided` döner.
- KK9: Devir istek/onay/red denetime düşer (`VaultOperationChangedV1`, vardiya kimliği ile).

## Kapsam dışı
Kasiyerden kasiyere doğrudan devir (önce iade, sonra verme yapılır), vardiya kapanışında otomatik iade, masa (dealer) saklayıcısı.
