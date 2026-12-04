# Spec 044: Otel ↔ casino bağlantısı (oyuncu-konuk, comp oda, F&B oda hesabı)

Modül: Hotel · Ürün: S Vista (S Plus ile birlikte kullanılırsa) · Durum: Kod tamam · Değer hareketi: **insan uzman finans onayı bekliyor**
Bağlantı yalnız Contracts: `CasinoPlayer.Contracts` (IPlayerStatusQuery), `Loyalty.Contracts` (DirectCompChangedV1), `FoodBeverage.Contracts` (FbRoomChargeRequestedV1).
Hotel S Plus olmadan çalışır: Spec 041–043 bu modüllere bağımlı değildir; yalnız bu özellikler casino verisi bekler.

## Kabul kriterleri
- KK1: `hotel.casino:link` misafiri oyuncuya bağlar (`IPlayerStatusQuery` ile oyuncu doğrulanır; yoksa hata). Bir oyuncu tenant içinde en çok bir misafire, bir misafir en çok bir oyuncuya bağlıdır (DB UNIQUE).
- KK2: `hotel.reservations:request` (casino host/marketing mobil talebi) `Source = CasinoHost|Marketing` ve oyuncu zorunlu rezervasyon talebi açar; kısıtlı oyuncu için talep açılamaz (`Hotel.PlayerRestricted`). Talep Spec 041 KK5 gereği `Requested` doğar, farklı kullanıcı onaylar. Onayda oyuncu rezervasyona bağlanır; rezervasyon ve oyuncunun bağlı misafiri varsa misafir atanır.
- KK3: Loyalty `DirectCompChangedV1` (Kind=Room; Change=Granted veya Approved) oda comp hakkı yazar: (tenant, CompId) tekil, oyuncu, para birimi, tutar. Tekrar teslim etkisizdir (inbox + PK).
- KK4: Folio `Comp` ödemesi: rezervasyonun oyuncusu zorunlu, oyuncu kısıtlı değil, ödeme para birimi hak para birimiyle aynı, tutar kalan hakkı (Σ hak − Σ otelin kapattığı comp ödemeleri, ters kayıtlar düşülür) aşamaz (`Hotel.CompInsufficient`). Okuma ve yazma oyuncu başına advisory kilit altındadır.
- KK5: `FbRoomChargeRequestedV1` tüketilir: oda numarası (RoomReference, kırpılmış, büyük/küçük harf duyarsız) Giriş yapmış rezervasyonun odasıyla eşleşirse folioya FoodBeverage kalemi (anahtar: F&B ödeme kimliği; tekrarda ikinci kalem yok, inbox ikinci güvence).
  Para birimi folioyunkinden farklıysa Spec 042 KK3 kuruyla çevrilir. Eşleşme yoksa, folio kapalıysa veya kur yoksa kayıt `unmatched_room_charges`'a Pending yazılır (kaybolmaz); `hotel.folios:assign_unmatched` bir foliya atar, `reject_unmatched` reddeder.
- KK6: `IHotelStayQuery` (Hotel.Contracts) oyuncunun şu anki konaklamasını (oda numarası, giriş/çıkış) casino tarafına verir; yoksa null.
- KK7: Reservation ve Folio olayları oyuncu kimliğini taşır (kişisel veri yok).

## Dışı
Loyalty'de comp tüketim izi, Finance/Accounting tüketimi, Opera/Elektra adaptörü, kapı kilidi.
