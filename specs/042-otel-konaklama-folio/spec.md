# Spec 042: Konaklama folio, ödeme, check-out

Modül: Hotel · Ürün: S Vista · Durum: Kod tamam · Değer hareketi: **insan uzman finans onayı bekliyor**
Kaynak: `docs/kararlar.md` Otel: folio, depozito, SPA, toplantı salonu, çamaşırhane; muhasebe otel hareketlerini otomatik kaydeder.
Ekranlar: hotel.folios, hotel.payments, hotel.settings. Kontrol listesi: `docs/para-kodu-kontrol-listesi.md` baştan uygulanmıştır.

## Kararlar
- Folio rezervasyonla 1:1'dir (FolioId = ReservationId); para birimi rezervasyonunkidir. İlk işlemde açılır (rezervasyon Onaylı veya Giriş yapmış).
- Folio defteri append-only'dir: kalem (borç) ve ödeme (alacak) satırları eklenir; düzeltme yalnız orijinale bağlı, tek seferlik, dört gözlü ters satırla yapılır.
- Tutarlar KDV dahil (brüt) ve folio para birimindedir. Vergi oranı satırda anlık görüntüdür; vergi = brüt − brüt/(1+oran), 2 ondalık, `MidpointRounding.AwayFromZero`.
- Tahsilat Finance'e ve muhasebeye yalnız Contracts olayıyla bildirilir (`HotelPaymentReceivedV1`, `HotelPaymentRefundedV1`, `HotelFolioChangedV1`); tüketim ilgili modüllerin işidir.

## Kabul kriterleri
- KK1: `hotel.folios:post` kalem ekler: tür FoodBeverage, Spa, MeetingRoom, Laundry, Other (RoomCharge yalnız KK2 gece posta işiyle yazılır); tutar > 0 (2 ondalık); açıklama (kişisel/sağlık verisi yazılmaz, en çok 200); vergi oranı: RoomCharge için oda tipininki, FoodBeverage için 0 (F&B'de beyan edilir), diğerleri için tesis varsayılanı (KK8). EntryId istemci idempotency anahtarıdır.
- KK2: `hotel.folios:post_nights` rezervasyonun giriş günü ile (bugün veya çıkış günü − 1) arasındaki her gece için oda ücreti satırı yazar. Anahtar (folio, gece tarihi) deterministiktir; ikinci çalıştırma etkisizdir; yalnız Giriş yapmış rezervasyonda.
- KK3: `hotel.payments:take` ödeme alır: Cash, Card, BankTransfer, Comp (Spec 044). Kısmi ödeme serbesttir; ödeme kalan bakiyeyi aşamaz, depozito (`IsDeposit`) hariç. Ödeme para birimi folioyunkinden farklıysa Configuration kuru kullanılır:
  TRY karşılığı = tutar × Alış kuru(ödeme birimi); folio tutarı = TRY karşılığı ÷ Satış kuru(folio birimi), 2 ondalık AwayFromZero. Kur yoksa `Hotel.ExchangeRateMissing`. Orijinal tutar, para birimi, kullanılan çapraz kur ve folio tutarı saklanır; tekrar istekte SAKLANAN tutar döner.
- KK4: Depozito Onaylı rezervasyonda da alınabilir; check-out'ta folio bakiyesinden düşer. Fazla depozito check-out'tan önce dört gözlü ters kayıtla iade edilir (aksi halde bakiye sıfırlanamaz).
- KK5: Ters kayıt: `hotel.folios:reverse_request` + farklı kullanıcı `hotel.folios:reverse_approve`. Onayda ters satır orijinalin tutar/para biriminde, karşı yönde eklenir; her orijinal en çok bir kez; ters satır tekrar ters edilemez. Onayda folio hâlâ açık olmalıdır. Ödemenin tersi `HotelPaymentRefundedV1` üretir.
- KK6: Denge: folio başlığında saklanan borç ve alacak toplamları satır toplamlarına DB tetikleyicisiyle eşitlenir; kapalı folioda borç = alacak; kapalı folioya satır eklenemez.
- KK7: `hotel.frontdesk:check_out`: eksik geceler KK2 ile yazılır; bakiye sıfır değilse `Hotel.FolioNotSettled`; bekleyen ters isteği varsa `Hotel.ReversalPending`. Başarıda folio ve konaklama kapanır, oda Dirty olur. Tekrar istek etkisizdir.
- KK8: Tesis vergi ayarı (varsayılan oran, ilk değer 0) `hotel.settings:propose` ile önerilir, `hotel.settings:approve` ile farklı kullanıcı onaylar; iki adım da denetime düşer.
- KK9: Her adım `Actor`, `Terminal`, `ReasonCode`, `CorrelationId` taşır; olaylar kayıttan kurulur ve `AuditContext` içerir; nakit tahsilat olayı kasa vardiyası bilgisi taşımaz (F&B ile aynı kural).
- KK10: Sorgu: folio görünümü (satırlar, borç, alacak, bakiye, vergi toplamı) ve imleçli konaklama listesi.

## Dışı
Acente faturası, e-fatura, gece denetimi toplu işi, Finance kasa girişi ve muhasebe yevmiyesi (tüketici modüllerin işi).
