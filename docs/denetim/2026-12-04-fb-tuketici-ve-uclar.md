# 2026-12-04 F&B nakit tüketicisi, sunucu uçları, Inspector testi

Dal: faz0/proje-paketi. Denetçi çalıştırılmadı (iş paketi sonu denetimine bırakıldı).

## 1. InspectorApiTests kararsızlığı
- Kök neden: test, "en az 2 PlayerChipsChangedV1 görününce" bekleyip hemen `PlayerRatedV1` (el sonu derecelendirmesi, chip olaylarından SONRA yazılır)
  ve `DeviceRejected` varlığını doğruluyordu. Olaylar ayrı outbox turlarıyla (1 sn döngü, her modül ve her test hostu için) denetime düşer;
  yük altında sayı koşulu doğru, diğer koşullar eksik kalabiliyordu. Sabit 15 sn bekleme de yük altında kısa kalıyordu.
- Çözüm: `Eventually.Until(read, condition)` yardımcısı (tests/Api/Sgt.Api.Tests/Eventually.cs): beklenen TÜM koşul sağlanana dek yoklar (60 sn tavan),
  süre dolarsa son değeri döner (Assert neyin eksik olduğunu gösterir). Yardımcının kendi testi var. Inspector, Floor ve yeni F&B testi kullanıyor.
- Kanıt: `dotnet test tests/Api/Sgt.Api.Tests` 3 kez üst üste yeşil (125 test), sonra tam çözüm yeşil (145).

## 2. FbCashReceivedV1 Finance tüketicisi
- `FbCashReceivedConsumer` (Finance.Application/FbCash): inbox + ödeme kimliği (PaymentId = çekmece işlem kimliği) ile idempotent.
  Tahsil eden kullanıcının açık vardiyası varsa `CashierShift.ReceiveFbCash` (Drawer +nakit, FbSales -nakit; dengeli; ters çevrilemez) ve kayıt Applied.
  Açık vardiya yoksa kayıt `Pending` (nakit kaybolmaz); desteklenmeyen para birimi/tutar `Rejected` (neden kodu saklanır). Her durum `FbCashReceiptChangedV1` denetim olayı.
- Tablo `finance.fb_cash_receipts` (migration FbCashReceipts): silinemez; yalnız Pending→Applied tek yönlü; asıl alanlar değişmez;
  Applied kaydın çekmece işlemi (aynı vardiya/tutar/para birimi) ertelenmiş kısıt tetikleyicisiyle zorunlu; Down, kayıt varken reddeder.
- Uçlar: `GET /api/v1/fb-cash?status=` (cage.fb_cash:view, imleçli), `POST /api/v1/fb-cash/{paymentId}/apply` (cage.fb_cash:apply; kasiyer kendi açık vardiyasına uygular,
  tekrar istek aynı sonuç, başka vardiyada uygulanmışsa 409). Ekran kataloğuna `cage.fb_cash` eklendi (72 -> 73).
- Kontrol listesi: append-only/tetikleyici testli; denge; idempotency; liste SQL'de filtreli ve imleçli; olay AuditContext taşır; modül sınırı yalnız Contracts
  (Finance.Application -> FoodBeverage.Contracts).
- Bilinen sınır: Pending kayıtları otomatik eritecek vardiya-açılış kancası yok; kasiyer uygular. Günlük kasa özetine F&B nakit/bekleyen sayısı eklenmedi (Contracts değişikliği; sonraki iş).

## 3. Sunucu uçları
- `GET /api/v1/loyalty/adjustments?status=&beforeAt=&beforeId=&take=` (loyalty.points:view): varsayılan Pending; Approved/Rejected/All; sayfalı (imleç), kiracı kapsamlı, filtre SQL'de.
- `GET /api/v1/players/{playerId}/host` (player.host:view): `{playerId, hostUserId, hostName}`; oyuncu yoksa 404.
- Doğum günü listesi satırına `hostName`. Ad, Identity'nin yeni sözleşmesinden (`IUserNameQuery`, yalnız görünen ad, kiracı kapsamlı) gelir.
- OpenAPI güncellendi; `clients/web/src/shared/api/generated/schema.d.ts` yeniden üretildi (yalnız bu dosya).
