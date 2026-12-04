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

## Dışı
Satın alma/tedarikçi, çok depo, maliyet ve stok değeri raporu, mutfak ekranı.
