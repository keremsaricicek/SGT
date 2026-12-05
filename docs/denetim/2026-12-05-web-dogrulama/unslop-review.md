# unslop-anything review: web panel, changed screens (2026-12-05)

Kapsam: features/hr (aday, fazla mesai, bahşiş, personel sonlandırma), features/assistant (durak talepleri, iş kalemleri, geçmiş listesi), shared/ui/DataGrid.tsx, globals.css (.grid-scroll, .list).
Yöntem: detector (`detect.js --platform web`): 22 dosya, bulgu yok. Ekran görüntüleri: Playwright, sahte API (şema tabanlı örnek veri), koyu/açık, 1440 ve 390 px. Yük/performans profillenmedi ("not profiled"). 200% zoom ve ekran okuyucu kontrolü yapılmadı.
Kayıt: `.unslop-anything/` klasörü ve chart yok; bu rapor docs altında tutuldu.

## Bulgular (sıralı)

1. **Kullanıcının görmediği kod değerleri (dinamik etiket).** `shared/i18n/dynamicLabel.ts` sözlükte olmayan kodu, anahtarın tamamı olarak gösteriyor (`hr.recruit.stage.Örnek` gibi). Yanlış veri ya da yeni bir kod geldiğinde kullanıcı nokta'lı anahtar görür. Mevcut test (`ReservationsPage.test.ts`) bu davranışı bilerek kilitliyor; değiştirmedim. Sahip kararı gerekir: kodun kendisini mi, yoksa anahtarı mı göstersin.
2. **Tanınmayan kimlik.** Yeni ekranlarda (fazla mesai, bahşiş dağıtımı, durak talepleri, iş kalemleri) personel/oyuncu yerine UUID'nin ilk 8 karakteri gösteriliyor (`00000000`). Bu bir kişiyi tanımlamıyor. Sicil no ya da ad gösterilmeli; mevcut sunucu yanıtları bunu sağlamıyorsa ayrıca bildirilmeli. Ask first.
3. **Hızlı kullanım.** Bahşiş katılımcısı, fazla mesai personeli ve durak talebi oyuncusu UUID elle yazılarak giriliyor. Her kayıt için yavaş bir iş. Mevcut izin formunun kalıbı bu; bir personel/oyuncu seçici gerekir. Ask first (ortak bileşen, kapsam dışı).
4. **Boş durum eksik.** Asistan sohbet paneli, oturum seçilmeden açıldığında boş bir alan gösteriyor; "henüz mesaj yok" metni yok. Düşük öncelik; yeni çeviri anahtarı gerektiriyor.
5. **Tutarsız görünüm.** Aday aşaması düz metin, diğer durumlar rozet (StatusBadge). Düşük öncelik.
6. **Seçili satır.** Bahşiş listesinde "Dağıtım" ile seçilen havuz görsel olarak işaretlenmiyor. Düşük öncelik.
7. **Üretilmiş görünüm.** Yeni ekranlar mevcut panel, tablo ve düğme kalıbını kullanıyor; ayrı bir stil yok. Tipik "şablon" işaretleri (renkli nokta, ikonlu kare, büyük harf başlık) bu ekranlarda yok. Sağlıklı.

## Düzeltilen (bu turda)
- Yatay taşma: DataGrid `.grid-scroll` kapsayıcısıyla panel içinde kalıyor (otel folyo tablosu).
- Asistan geçmiş listesi: madde işareti/girinti kaldırıldı, düğmeler panel içinde (`.list`).

## Doğrulama
- Koyu/açık 1440 px ve 390 px: yatay sayfa taşması 0; köşe yarıçapı en fazla 3 px; konsol hatası yok (sahte veri kaynaklı anahtar uyarıları giderildi).
- Gerçek veriyle, 200% zoom ve ekran okuyucuyla kontrol YAPILMADI.
