# Web: F&B ve muhasebe ekranları (04.12.2026, faz0/proje-paketi, yalnız clients/web)

Eklenenler (hepsi ekran kodu yetkisiyle, TR/EN, her işlem ayrı pencerede, tipler gen:api'den):
- F&B: `/fb/adisyon` (liste, aç), `/fb/adisyon/[id]` (kalem ekle, yer/masa ata, kalem iptal isteği, dört gözlü iptal kararı, kapat; ödeme: nakit / comp+oyuncu / oda hesabı), `/fb/menu` (tanım, fiyat, aktif/pasif), `/fb/satis-yerleri`, `/fb/stok` (kalem, mal kabul, sayım, fire, hareketler), `/fb/recete`, `/kasa/fb-nakit` (Pending → vardiyaya uygula; cage.fb_cash).
- Muhasebe: hesap planı (+standart tohum), yevmiye (imleçli liste, giriş, satır ayrıntısı, ters kayıt öner; girişte para birimi bazlı denge göstergesi, bigint toplama), ters kayıt onayı, eşleme (geçerli/öneriler, öner/onayla, eşlemesiz anahtar uyarısı), askıdaki olaylar (yeniden işle, imleç turu), dönem kapanışı, mizan, bilanço (TRY denge göstergesi), gelir tablosu.
- Menü: yeni gruplar F&B ve Muhasebe; 12 yeni Fluent simgesi; metinler `tr.fbAccounting.ts` / `en.fbAccounting.ts`.
- Test: 44 dosya, 154 test yeşil (servis, sayfa yetki kapıları, yardımcılar, menü). lint, typecheck, build temiz.

## Sunucu boşlukları (uydurulmadı)
- F&B'de yer/masa kataloğu yok: yer serbest metin (`place`); `floor/tables` casino masalarıdır.
- Bekleyen kalem iptallerini tüm adisyonlarda listeleyen uç yok; iptal kararı adisyon ayrıntısından verilir.
- Menü kategorisi listesi ucu yok (kategori ürün alanıdır). Hesap planında tek hesap getirme ucu yok.
- Ters kayıt/eşleme önerisi için "öneren" kullanıcı adı yok, yalnız kimlik gösterilir.
- Oyuncunun kullanılabilir comp bakiyesini gösteren, F&B ödemesine özel uç yok; comp yeterliliğini sunucu denetler.

## Gözden geçirme (unslop-anything, better-interface; hafifletilmiş, detector çalıştırılmadı)
Ekran görüntüsüyle bulunan ve düzeltilenler: `.figure span` iç içe Amount/rozeti bozuyordu (`.figure > span` yapıldı); satır toplamlarında gereksiz yeşil (işaretsiz yapıldı); reçete satır kutularına başlık eklendi.
Not verified: dar ekran/200% yakınlaştırma, ekran okuyucu, performans. Ekran görüntüsü: adisyon detayı (koyu), yevmiye girişi (açık), bilanço (açık/koyu), scratchpad `shots/`; köşe ≤3px, oval düğme yok, genel arama yok.
