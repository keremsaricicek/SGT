# Spec 021: Oyuncu belge yükleme

Modül: CasinoPlayer · Ürün: S Plus · Durum: Taslak (03.12.2026)
Ekran: player.documents (kimlik ve ilgili belge taramaları)

## Amaç
Resepsiyon, oyuncunun kimlik/ikamet belgesi taramasını oyuncu kartına yükler. Dosya kişisel veridir: şifreli saklanır,
her görüntüleme denetime düşer. Spec 005 "belge taraması" kapsam dışıydı; bu spec onu ekler.

## Kabul kriterleri
- KK1: `player.documents:upload` yetkilisi belge yükler: tür (Kimlik, İkamet, Kaynak, Diğer), dosya adı, içerik türü, içerik.
  İzinli türler: PDF, JPEG, PNG. En çok 5 MB; boş dosya olmaz. İçeriğin ilk baytları bildirilen türle uyuşmalıdır.
- KK2: Oyuncu başına en çok 20 aktif belge. Dosya adı yoldan arındırılır (en çok 200 karakter).
- KK3: Dosya içeriği `IPersonalDataProtector` (AES-GCM) ile şifrelenip dosya depolama portuna yazılır; dosya adı
  veritabanında şifrelidir. Veritabanında içeriğin SHA-256 özeti tutulur; indirmede doğrulanır, uyuşmazsa hata.
- KK4: Depolama bir porttur (`IPlayerDocumentStore`); dosya sistemi adaptörü Infrastructure'dadır. Depolama anahtarı sunucuda
  üretilir (kullanıcı girdisi yol olamaz).
- KK5: `player.documents:view` yalnızca üst veriyi listeler (tür, ad, boyut, yükleyen, zaman). Dosya adı çözülür; içerik gelmez.
- KK6: `player.documents:download` içeriği verir; gerekçe kodu zorunludur ve her indirme `DocumentViewed` olarak geçmişe/denetime düşer.
- KK7: `player.documents:archive` belgeyi arşivler (mantıksal); kayıt ve dosya silinmez, DB tetikleyicisi silmeyi ve
  arşiv dışı alan değişimini reddeder. Arşivli belge indirilemez.
- KK8: Geçmiş/denetim detayında dosya adı veya içerik bulunmaz; yalnızca belge türü.

## Kapsam dışı
Virüs taraması, OCR, nesne depolama (S3) adaptörü, saklama süresi sonunda imha işi.

## Sonraki iş
Saklama/imha süreci: yasal saklama süresi dolan arşivli belgelerin dosyası yalnızca ayrı bir imha sürecinden silinir
(ayrı yüksek yetki kodu + dört göz + denetim kaydı). Arşivleme dosyayı asla silmez. Yükleme hatasında öksüz dosya
yalnızca satırın hiç yazılmadığı DB kontrolüyle kesinleşirse temizlenir. Belge kökü (`CasinoPlayer:DocumentRoot`)
zorunlu yapılandırmadır ve yedek kapsamındadır.
