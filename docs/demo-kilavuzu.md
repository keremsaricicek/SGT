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
| 9. Masa fill/drop | Masalar > Fill / credit, Drop sayımı | Ana kasa stoğu, onaylı fill, **onay bekleyen fill**, fark işaretli drop sayımı |
| 10. Slot vitrini | Slot > Jackpot, Oturumlar, TITO, Progressive | Onaylı ve bekleyen el ödemesi, açık kart oturumu, TITO biletleri, **Büyük/Mini progressive** |
| 11. Promosyon | Sadakat > Promosyon, Turnuvalar | HOSGELDIN kuponları (biri bozdurulmuş), 4 kayıtlı **turnuva** |
| 12. Otel ek | S Vista > Fiyat planları, Gruplar, Faturalar, Kat hizmeti | Erken rezervasyon planı, **grup bloğu**, kesilmiş fatura, kat görevleri |
| 13. Gözetim ve bildirim | Gözetim olayları, üstteki Bildirimler | Açık olay (müdür notlu), onay bekleyen comp ve progressive vuruşu bildirimleri |

Aynı oyuncu (Volkov) casino kartında, slot/kasa özetinde ve otel folyosunda görünür; veriler birbirine bağlıdır.

## Notlar
- Eksik veya yanlış gördüğünüz her şeyi not edin; teknik ekip düzeltir.
- Başka kullanıcılar: `kasiyer1`, `pitboss`, `slotmudur`, `host` (şifreler `deploy/.env` içinde). Bunlar yalnız kendi rollerinin ekranlarını görür.
- Daha büyük veri (500 oyuncu, 30 gün) için `deploy/.env` içinde `SGT_DEMO_SCALE=Full` yapıp `build/demo.sh reset --yes` çalıştırın.

## Son 7 gün ve yazma adımları (Spec 056)
- Demo verisi bugüne kadar **7 güne** yayılır: her gün F&B adisyonları (bar ve restoran, nakit), otel oda temizliği
  (her gün farklı bir oda) ve personel vardiyaları yazılmış olur. Daha uzun demo (Full) için de son 7 gün dolu gelir.
- Bugünün açık kasa vardiyası **müdürdür**; böylece müdür buy-in yapabilir (kasiyer hesap ekranına erişmez).
- Sunumda elle yapılabilecek işlemler (betik de bunları yapar; ilk üçü Spec 056, kalanı yeni):
  1. **Buy-in**: Oyuncu hesabı (`/hesap/P000002`) > Buy-in > tutar 5.000 TRY.
  2. **Comp talebi ve onay**: Host comp ister (2.500 TRY, onay eşiği 2.000 TRY) > müdür Comp ekranında kararı kaydeder.
  3. **Folio tahsilatı**: Volkov'un S Vista rezervasyonu > Tahsilat al > 200 TRY nakit.
  4. **Masa fill**: pit boss (`pitboss`) Masalar > Fill / credit > Masa fill ister; müdür kararı kaydeder.
  5. **El ödemesi**: slot müdürü (`slotmudur`) Slot > Jackpot > El ödemesi kaydet; müdür onaylar.
  6. **TITO**: müdür Slot > TITO > Bilet bas; kasiyer (`kasiyer1`) Kasa > TITO > Bozdurma talebi (basan ≠ bozduran).
  7. **Kupon**: müdür Sadakat > Promosyon > HOSGELDIN > Kupon ver (oyuncu P000030).
  8. **Fatura**: Otel > Faturalar > Fatura kes (faturasız kapanmış suit konaklaması seçilir).
- Betik (tarayıcıda, gerçek formlarla): `clients/web/scripts/demo-scenario.mjs`. Önce bu sekiz yazma adımını yapar, sonra
  okuma kontrollerini koyu ve açık temada çalıştırır; 8 görüntü (4 ekran × koyu/açık) `docs/denetim/2026-12-09-demo/` içine yazılır.
  Çalıştırma: `SGT_FAKE_OIDC=http://127.0.0.1:8099 SGT_OIDC_AUTHORITY=http://127.0.0.1:8099/realms/sgt node scripts/demo-scenario.mjs`
  (yerel sahte OIDC için `node scripts/demo-fake-oidc.mjs 8099`).
- Betik her çalıştırıldığında yazma adımlarını yeniden yapar (yeni buy-in, comp, fill, el ödemesi, bilet ve tahsilat kayıtları oluşur; fatura adımı yeni faturasız konaklama bulamazsa hata verir); önce
  `build/demo.sh reset --yes` ile temiz veri alın, sonra bir kez çalıştırın.

## Demo verisi ve tekrar güvenliği
- Vitrin verisi (masa fill/drop, el ödemesi, oturum, TITO, progressive, kupon, turnuva, fiyat planı, grup bloğu, fatura, kat görevleri,
  gözetim olayı) `Sgt.DemoData/Steps/` altındaki adımlarla yazılır; hepsi modül komutlarından geçer. Aynı tenant'a ikinci yükleme
  hiçbir şey yazmaz (tamamlanma işareti). Dört göz adımlarında isteyen ve onaylayan farklı demo kullanıcılarıdır.
- Kullanıcı yetkileri: kasiyer Kasa > TITO'yu görür (bozdurma); host Promosyon ekranını görmez, kupon müdürle verilir.
