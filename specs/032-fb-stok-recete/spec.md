# Spec 032: F&B stok ve reçete (basit)

Modül: FoodBeverage · Ürün: S Plus · Durum: Kod tamam
Ekranlar: fb.stock, fb.recipes
Kaynak: `docs/kararlar.md` F&B: "depo, reçete ile otomatik düşüm, sayım ve fire".

## Kararlar
- Tek depo (tenant başına). Malzemenin bir birimi vardır (kg, lt, adet…); miktar 3 ondalıklıdır. Maliyet/değer takibi yok (satın alma ayrı iş).
- Stok hareketi append-only'dir; bakiye hareketlerin toplamıdır (malzeme satırında önbellek, aynı işlemde güncellenir; xmin ile çakışma).
- Satış düşümü bakiyeyi eksiye indirebilir (bar satışı durmaz); sayım farkı ve fire eksiye indiremez.

## Kabul kriterleri
- KK1: `fb.stock:receive` yetkilisi malzeme tanımlar ve mal kabulü girer (miktar > 0). `MovementId` idempotency anahtarıdır.
- KK2: `fb.recipes:define` yetkilisi menü ürününe reçete tanımlar (malzeme + birim başına miktar > 0); yeniden tanım eskisinin yerine geçer ve denetime düşer.
- KK3: Adisyon kapanınca net satılan adet × reçete miktarı kadar `Sale` hareketi yazılır (ters kalemler düşülmüş). Reçetesiz ürün düşüm üretmez.
  Aynı adisyon için düşüm bir kez yazılır (tetikleyici + `(tenant, kaynak, malzeme)` tekil kısıtı).
- KK4: `fb.stock:count` yetkilisi sayım girer; sayılan − bakiye farkı `CountAdjustment` hareketi olur (sıfır fark hareket üretmez). Gerekçe kodu zorunlu.
- KK5: `fb.stock:waste` yetkilisi fire girer (miktar > 0, bakiyeyi aşamaz, gerekçe metni zorunlu).
- KK6: Hareket ve bakiye listelenir; her hareket `FbStockChangedV1` ile denetime düşer. Hareketler UPDATE/DELETE'e kapalıdır.
- KK7: Bakiye = hareketler toplamı (testli).

- KK-V1 (veri sağlığı): Reçete yeniden tanımı eskisini silmez; yeni sürüm satırları eklenir (güncel = en yüksek sürüm), satırlar append-only ve menü/malzeme FK'lidir; her sürüm
  tanımlayanın `Actor/Terminal/ReasonCode/CorrelationId` bilgisini taşır.
- KK-V2: Satış düşümünün hareket kimliği rastgele üretilir (istemci kimliğiyle çakışıp kapatmayı engelleyemez); tekrar koruması `ux_stock_movements_sale_once` (adisyon, malzeme) ile yapılır.
- KK-V3: Stok bakiyesinin `>= 0` DB kısıtı bilinçli yoktur: satış düşümü bakiyeyi eksiye indirebilir (bar satışı durmaz); mal kabul/fire/sayım eksiye indiremez (uygulamada).
- KK-V4 (saklama): `tabs`, `tab_lines`, `tab_payments`, `stock_movements`, `recipe_lines` ve Reporting `target_proposals` değer/denetim kaydıdır; yasal saklama süresi dolmadan silinmez
  (tesis muhasebe politikasına göre, öneri en az 10 yıl). Arşivleme dönem bölümleme (partition) ile yapılır, DELETE ile değil. Kişisel veri `player_id` kimliğidir; serbest metin alanlarına (`note`) kişisel/sağlık verisi yazılmaz.

## Dışı
Satın alma/tedarikçi, çok depo, maliyet ve stok değeri raporu, mutfak ekranı.
