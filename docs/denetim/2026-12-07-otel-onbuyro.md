# Otel ön büro (Spec 068-074)

Kapsam: rezervasyon değiştirme/garanti/çoklu oda, walk-in/oda değişimi/upgrade/çıkış ücreti, kapı kartı, otel raporları, grup bloğu + ana folio, paket fiyat, kat hizmetleri.

Güvenlik düzeltmeleri: oda değişiminde eski kartlar iptal + yeni kart (kart basma ek ücretten sonra, commit düşerse cihazda geri alınır); grup transferinde blok/üyelik/folio sahipliği doğrulanır; grup tahsilatı önce bloğu yükler.

Açık: Identity ekran kataloğuna eklenmeli (bu işin kapsamı dışı bırakıldı):
- hotel.reservations: modify, guarantee; hotel.frontdesk: walk_in, move_room, departure_fee; hotel.housekeeping: assign
- yeni (S Vista): hotel.keys [issue, cancel], hotel.groups [define, pickup, transfer, pay, close], hotel.packages [define, deactivate], report.hotel []
- ScreenCatalogTests sayısı 140 -> 144 (diğer ajanın değişikliği de sayıyı etkileyebilir)
- Katalog eklenince tests/Api/Sgt.Api.Tests/HotelFrontOfficeApiTests.cs içindeki Skip kaldırılmalı (5 test, HTTP akışları + DB tetikleyicileri).

Test dışı durum: Api testlerinde DemoSeed (FoodBeverage.CompInsufficient), DemoUsers ve ApprovalInbox hataları otel dışı.
