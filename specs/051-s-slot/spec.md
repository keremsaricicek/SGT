# Spec 051: S Slot (slot verisi modülü)

Modül: Slot · Ürün: S Slot (lisans anahtarı `SSlot`; S Plus gerekmez) · Durum: Uygulandı
Ekranlar: slot.inventory, slot.meters, slot.performance, slot.maintenance, slot.alerts (alan "slot": slot müdürü şablonu kapsar)

## Amaç
NEXIO'nun yerine geçen slot veri katmanı. Spec 009 (S Plus'taki makine/sayaç ekranları) ile çoğaltma yoktur:
S Slot kendi envanter ve okuma kayıtlarını tutar, her kabul edilen okumayı **tek giriş sözleşmesi**
`GamingFloor.Contracts.SlotMetersReportedV1` ile (Source = "SSlot") S Plus'a bildirir. Elle giriş, CSV ve cihaz (SMIB) aynı yolu kullanır.
S Slot tek başına da çalışır; S Plus varsa oradaki makine aynı varlık numarasıyla tanımlıdır.

## Kabul kriterleri
- KK1 Envanter: `slot.inventory:define` makine tanımlar: varlık numarası (tenant içinde benzersiz), konum, marka, model, kupür (> 0),
  para birimi (TRY/EUR/GBP/USD), teorik hold % (0-100, 2 ondalık). `slot.inventory:view` listeler (sayfalı) ve makine kartını gösterir.
- KK2 Sayaç: okuma birikimlidir: coin in, coin out, jackpot, games played, drop (kasa nakit sayacı); hepsi ≥ 0, tutarlar en çok 2 ondalık.
- KK3 Giriş yolları: elle (`slot.meters:enter`), toplu CSV (`slot.meters:import`), cihaz (`slot.meters:ingest`). CSV başlıklı, sütun adlarıyla
  (`asset_number,read_at,coin_in,coin_out,jackpot,games_played[,drop,reference,reset,note]`), en çok 5000 satır; her satır ayrı değerlendirilir.
- KK4 Tek olay: kabul edilen her okuma (yöntem ne olursa olsun) outbox üzerinden `SlotMetersReportedV1` üretir (Source "SSlot", Reference = okuma referansı).
- KK5 Idempotency: referans tenant içinde benzersizdir. Aynı referans aynı içerikle tekrar gelirse yeni okuma/olay oluşmaz ve sonuç aynıdır;
  farklı içerikle gelirse `DuplicateRequestMismatch` (409).
- KK6 Append-only: okumalar ve düzeltmeler DB tetikleyicisiyle UPDATE/DELETE'e kapalıdır. Okuma zamanı öncekinden sonra olmalıdır.
  Sıfırlama yalnızca `reset` işaretiyle ve açıklamayla kabul edilir; sıfırlamadan sonra fark yeni değerin kendisidir.
- KK7 Düzeltme: sayaç geri giderse okuma reddedilir. Yanlış girilmiş bir iş günü `slot.meters:adjust` ile eksi/artı fark taşıyan ayrı
  düzeltme kaydıyla (açıklama + idempotency anahtarı zorunlu) düzeltilir; okuma değişmez.
- KK8 Performans (`slot.performance:view`): makine/iş günü (KKTC saati), en çok 31 gün: giren, çıkan, jackpot, kazanç (= giren − çıkan − jackpot),
  oyun sayısı, drop, gerçek hold % (kazanç / giren; giren 0 ise yok), teorik kazanç (giren × teorik hold), fark. Faaliyet = okuma farkları + düzeltmeler.
  Toplamlar para birimi başına verilir.
- KK9 Arıza/bakım (`slot.maintenance:open|close`): makineye bağlı kayıt açılır (Fault/Maintenance, açıklama, referans), çözüm açıklamasıyla bir kez kapanır.
- KK10 Uyarı (`slot.alerts:acknowledge`): sayaç önceki okumadan küçük ve sıfırlama işaretsizse okuma reddedilir ve "anormal sayaç düşüşü" uyarısı
  üretilir (aynı deneme tekrarında çoğalmaz); operatör "görüldü" işaretler.
- KK11 Denetim: makine tanımı, elle giriş, içe aktarma özeti, düzeltme, arıza/bakım ve uyarı onayı `SlotChangedV1` ile denetime düşer
  (Actor, Terminal, ReasonCode, CorrelationId). Cihaz okumaları tek tek denetlenmez (hacim); okuma kaydı zaten kalıcıdır.
- KK12 Her sorgu ve komut tenant kapsamlıdır.

## Kapsam dışı
Gerçek SMIB/SAS/G2S protokolü (yalnızca entegrasyon adaptöründe yazılır; bu spec cihaz sonrası HTTP girişini kurar), NEXIO API adaptörü,
makine olayları (kapı, hata kodu), oyuncu slot oturumu, jackpot onayı (Spec 009 slot.jackpot).
`SlotMetersReportedV1` drop alanı taşımaz; drop yalnızca S Slot içinde saklanır (sözleşme değişikliği ayrı sürüm gerektirir).
Düzeltmeler S Plus'a bildirilmez.
