# Otel (S Vista) olayları: Finance ve Accounting bağlantısı (2026-12-05)

Dal: faz0/proje-paketi. Hotel koduna dokunulmadı (yalnız Hotel.Contracts okundu). finans-denetci çalıştırılmadı; finans etiketi + teknik lider onayı gerekir.

## 1. Finance: otel nakit hareketi
- Tüketiciler: `HotelPaymentReceivedV1` (ödeme/depozito) ve `HotelPaymentRefundedV1` (iade). Yalnız Method=Cash çekmeceye dokunur; kart/havale Finance'te hareket değildir.
- Tutar ödemenin ALINDIĞI para birimindedir (kasaya giren fiziksel nakit); folio karşılığı Accounting tarafındadır.
- Kalıp FbCash/StaffPayout ile aynı: EfInbox idempotent; `Money.Of`'a ulaşmadan bozuk olay `Rejected` kaydı olur; işlemi yapanın açık vardiyası yoksa (ya da iade için çekmece yetmezse) görünür `Pending`; kasiyer `POST /api/v1/hotel-cash/{id}/apply` (ekran `cage.hotel_cash`, view/apply) ile uygular.
- Kimlik: SHA-256(tenant, tür, kaynak) = hareket kimliği = çekmece işlem kimliği. Kaynak: ödeme kimliği (Receipt) / ters kayıt kimliği (Refund). Tekrar kararı ayrıca UNIQUE (tenant, kind, source_id).
- Uygulama: satır `FOR UPDATE`; Pending değilse 409 (`ConcurrencyConflictException`); aynı vardiyada tekrar = aynı sonuç.
- DB (migration `HotelCashMovements`): CHECK (durum, tür, akış, tutar>0, TRY/EUR/GBP/USD), guard tetikleyicisi (silinmez, yalnız Pending→Applied), iki yönlü ertelenmiş tetikleyici (Applied kaydın eşleşen çekmece işlemi var; HotelCashReceipt/Refund çekmece işlemi eşleşen Applied kayıt olmadan yazılamaz).
- Domain: `CashierShift.ReceiveHotelCash` / `RefundHotelCash` (karşı hesap `HotelSales`), çekmeceden ters çevrilemez. Denetim olayı `HotelCashMovementChangedV1`.
- Migration yeni (StaffPayouts'a eklenmedi; yeni tablo). Up→Down→Up `MigrationRollbackTests` içinde geçti (Down, kayıt varsa reddeder).

## 2. Accounting: `HotelFolioPostingConsumer` (HotelFolioChangedV1)
- Anahtarlar: `hotel.charge.{room,spa,meeting_room,laundry,other}`, `hotel.payment.{cash,card,bank_transfer,comp}`, `hotel.deposit.{cash,card,bank_transfer}`. Gerçek tutarı folio para biriminde brüt; vergi oranı eşlemede (brüt−net=vergi). Ters kayıt aynı anahtarla negatif.
- Eşleme tohumu yok: eşleme yoksa askıya (kaybolmaz). Kimlik/tekrar: mevcut AutoPoster (HMAC kimlik, UNIQUE kaynak anahtarı); kaynak kimliği folio kalem kimliği.
- Denge: TRY/EUR/GBP/USD yevmiye kurulumu mevcut JournalPoster'dadır (kur yoksa askı).

## 3. F&B oda hesabı çifte kayıt
- `FoodBeverage` türü folio kalemi (ve ters kalemi) gelir olarak YAZILMAZ; F&B geliri `fb.room_charge` ile bir kez tanınır. Eşleme kuralı: `fb.room_charge` borç hesabı = otel gelir/tahsilat eşlemelerindeki misafir folio alacağı hesabı.
- Finance: oda hesabı nakit değildir; Finance'te kayıt yok.

## Bilinen sınırlar (Hotel Contracts değişince çözülür)
- Folio olayı kalemin F&B kaynaklı mı elle girilmiş mi olduğunu taşımaz; elle girilen FoodBeverage folio kalemi de gelir yazılmaz (güvenli taraf: çifte kayıt yok, eksik kayıt riski).
- Depozito iadesi olayda depozito olarak ayırt edilemez; ödeme anahtarıyla ters yazılır (depozito ve ödeme anahtarları aynı kasa/banka hesabına eşlenmeli).
- Yabancı para ödeme: Accounting folio para birimi/FolioAmount ile yazar; kur farkı yevmiyesi yok.

## Testler
Finance 197 (HotelCashTests 15), Accounting 87 (HotelPostingTests 10), API (HotelCashApiTests: paralel uygula, DB tetikleyicileri, migration), ScreenCatalog 127. OpenAPI yeniden üretildi.
