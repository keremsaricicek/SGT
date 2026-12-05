# Spec 033: F&B ödeme bağlantıları: comp, nakit tahsilat, oda hesabı

Modül: FoodBeverage · Ürün: S Plus · Durum: Kod tamam · Değer hareketi: **insan uzman finans onayı bekliyor**
Kaynak: `docs/kararlar.md` F&B: "ödeme: comp ile ücretsiz (ve satış)"; otel folio sonraki faz.

## Kararlar
- Oyuncu comp ödemesi, Loyalty'de verilmiş **Food** türündeki etkin (Granted/Approved) doğrudan comp'lara karşı düşülür.
  Kalan hak = Loyalty'nin etkin Food comp toplamı (para birimi bazında) − F&B'nin aynı oyuncu için kapattığı comp ödemeleri.
  Loyalty tarafında tüketim izi tutulmaz; bu bağlantı `IPlayerCompQuery` (Loyalty.Contracts) ve `FbCompRedeemedV1` ile kurulur.
- Nakit tahsilat Finance'e `FbCashReceivedV1` olayıyla bildirilir. Finance'te nakit kabul eden mevcut Contracts yoktur;
  Finance tüketimi (kasa vardiyası/çekmece kuralı) ayrı iştir. Olay vardiya/çekmece bilgisi taşımaz; terminal ve kullanıcı taşır.
- Oda hesabı yalnız `FbRoomChargeRequestedV1` olayıdır; otel folio sonra tüketir.

## Kabul kriterleri
- KK1: Comp ödemesinde oyuncu `IPlayerStatusQuery` ile okunur: yoksa hata, kısıtlıysa `FoodBeverage.PlayerRestricted` ve hesap kapanmaz.
- KK2: Comp tutarı oyuncunun aynı para birimindeki kalan Food comp hakkını aşamaz (`FoodBeverage.CompInsufficient`). Aynı oyuncunun paralel
  kapatmaları `pg_advisory_xact_lock` ile serileştirilir; hak aşılamaz.
- KK3: Kapanışta her `Comp` ödemesi için `FbCompRedeemedV1`, her `Cash` ödemesi için `FbCashReceivedV1`, her `RoomCharge` için
  `FbRoomChargeRequestedV1` aynı işlemde outbox'a yazılır (para birimi, tutar, adisyon, oyuncu/oda referansı, `AuditContext`). Olaylar kayıttan kurulur.
- KK4: Adisyonun oyuncusu varsa comp ödemesinin oyuncusu aynı olmak zorunda değildir (başka oyuncunun comp'u ile ikram edilebilir); kısıt ve hak o oyuncudan okunur.
- KK5: Kapatma idempotenttir: aynı ödemelerle tekrar istekte yeni olay üretilmez.
- KK6: Ödeme kayıtları append-only; comp/nakit/oda toplamı adisyon toplamına eşittir (testli).

- KK-V1 (veri sağlığı): Oda referansı harf/rakamla başlar; harf, rakam, boşluk, `.`, `/`, `-` içerir; en çok 20 karakter (uygulama ve DB CHECK aynı kuralı uygular).
- KK-V2 (comp hakkı kilidi): Food comp tüketim izi yalnız F&B'dedir (tek yetkili modül). Loyalty yalnız hak verir (`IPlayerCompQuery` toplamı yalnız artar; verilen hak
  geri alınmaz/harcanmaz). F&B hak okuma ile yazmayı oyuncu başına advisory kilit altında yapar. Loyalty ileride hak iptali/harcaması eklerse bu yalnız Contracts
  üzerinden "tüket/serbest bırak" çağrısıyla ve aynı kilit sözleşmesiyle yapılır; aksi halde iki modül aynı hakkı iki kez harcayabilir.

## Dışı
Finance kasa girişi (tüketici), Loyalty'de comp tüketim izi, otel folio.
