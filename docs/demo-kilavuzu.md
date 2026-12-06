# Demo kılavuzu (S Plus + S Slot + S Vista)

Tamamı sahte veridir; gerçek kişi, kart veya üretim bilgisi yoktur.

## Açmak (bir kez)
1. Bilgisayarda **Docker Desktop** açık olsun (Node.js da kurulu olsun).
2. Proje klasöründe şunu çalıştırın: `build/demo.sh up`
3. İlk açılış birkaç dakika sürer. Bitince ekranda adresler ve kullanıcı adları çıkar.
4. Tarayıcıda **http://localhost:3000** açın.

Kapatmak: `build/demo.sh down`. Her şeyi silip baştan kurmak: `build/demo.sh reset --yes`.

## Giriş
- Kullanıcı: **mudur** (Casino müdürü; tüm ekranları görür).
- Şifre: `deploy/.env` dosyasında `SGT_DEMO_PASSWORD` satırı.

## Gezinti (yaklaşık 10 dakika)
Soldaki menü ve üstteki **S Plus / S Vista** düğmesiyle gezin. Ürün değiştirirken sayfa yeniden yüklenmez.

| Adım | Nereye | Ne görürsünüz |
|---|---|---|
| 1. Oyuncu | Oyuncu arama, **P000002** (Volkov) | Oyuncu kartı, aktif kart, **bağlı otel rezervasyonu** |
| 2. Kasa ve masa | Kasiyer devri, Canlı chip takibi, Inspector el sonu | Açık kasa vardiyası, çip satışı (buy-in), açık masalar, el sonuçları |
| 3. Slot | Slot > Makineler, Makine performansı | 30 makine, 7 günlük sayaçlar, makine kazancı |
| 4. Comp | Sadakat > Comp talebi | Host'un verdiği ve müdürün onayladığı comp'lar |
| 5. S Vista | Üstte **S Vista** > Rezervasyonlar > Volkov | 12 oda, casino kaynaklı konaklama, folio: oda ücreti, **comp ödemesi**, restoran (F&B) oda hesabı |
| 6. Muhasebe | **S Plus** > Muhasebe > Yevmiye | Elle kayıtlar ve otel/F&B'den **otomatik** gelen kayıtlar |
| 7. İK | İK > Bordro | 8 personel, geçen ayın bordrosu |
| 8. Özet | Raporlar > Günlük özet (tarih: dün) | Kasa, canlı oyun, slot, sadakat tek sayfada |

Aynı oyuncu (Volkov) casino kartında, slot/kasa özetinde ve otel folyosunda görünür; veriler birbirine bağlıdır.

## Notlar
- Eksik veya yanlış gördüğünüz her şeyi not edin; teknik ekip düzeltir.
- Başka kullanıcılar: `kasiyer1`, `pitboss`, `slotmudur`, `host` (şifreler `deploy/.env` içinde). Bunlar yalnız kendi rollerinin ekranlarını görür.
- Daha büyük veri (500 oyuncu, 30 gün) için `deploy/.env` içinde `SGT_DEMO_SCALE=Full` yapıp `build/demo.sh reset --yes` çalıştırın.
