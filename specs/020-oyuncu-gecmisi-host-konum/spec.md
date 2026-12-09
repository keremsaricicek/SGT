# Spec 020: Oyuncu geçmişi, host atama ve konum

Modül: CasinoPlayer · Ürün: S Plus · Durum: Taslak (03.12.2026)
Ekranlar: player.history, player.host, player.locator (docs/s-plus-ekranlar.md O2, O4)

## Amaç
Personel, oyuncunun kendi kartı üzerindeki işlem geçmişini görür; her oyuncunun sorumlu host'u olur; oyuncunun şu an
nerede olduğu (masa/slot) o oyuncunun ekranından sorulur. Genel "herkes nerede" araması yoktur.

## Kabul kriterleri
- KK1: Oyuncu üzerindeki her işlem (kayıt, düzeltme, kart, kısıtlama, host...) `player_history`ye eklenir: tür, kısa detay,
  yapan, terminal, gerekçe kodu, zaman. Kayıt eklenir, değiştirilmez, silinmez (DB tetikleyicisi). Detayda kişisel veri yoktur.
- KK2: `player.history:view` geçmişi tarih aralığıyla sorar: `from` ve `to` zorunlu, `from <= to`, en çok 92 gün,
  en yeni önce, en çok 200 kayıt. Aralık dışı istek 400 döner.
- KK3: `player.host:assign` oyuncuya host atar veya kaldırır; aynı host'u tekrar atamak hata verir. Atama denetime düşer.
- KK4: `player.host:view` bir host'un oyuncularını listeler (en çok 200; yalnızca oyuncu no ve ad).
  Diğer modüller için `IHostPortfolioQuery` (Contracts) aynı bilgiyi verir.
- KK5: `player.locator:view` tek oyuncunun konumunu sorar: konum kaynakları port üzerinden toplanır (masa: GamingFloor
  `IPlayerLocationQuery`; slot: kaynak yoksa boş). Oyuncu yoksa 404; konum yoksa boş liste. Arama terimiyle toplu konum yoktur.
- KK6: Konum sorgusu bir okumadır: geçmişe yazılmaz, yalnızca ekran yetkisi ister.

## Kapsam dışı
Kasa/oyun geçmişinin başka modüllerden birleştirilmesi (olay tüketimi sonraki iş); slot konum kaynağı (S Slot oyuncu takibi gelince).
