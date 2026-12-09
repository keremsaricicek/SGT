# Spec 070: Yazdırma altyapısı (PDF şablon servisi) + kasa vardiya fişi + makbuz

Modül: BuildingBlocks (+ Finance küçük ekleme) · Ekran: `cage.shift` (print), `cage.receipt` (print) · Durum: sunucu uygulandı (yapım listesi #15)

## Kabul kriterleri
- KK1 `IPdfRenderer` (BuildingBlocks) şablondan çıkan `PrintDocument` modelini PDF'e çevirir; uygulama `PdfSharpRenderer` (Infrastructure). Kütüphane: PDFsharp 6 (MIT); yazı tipi Liberation Sans (SIL OFL) gömülü. QuestPDF seçilmedi: Community lisansı yıllık 1 milyon USD gelir altına sınırlı, ticari ürün için ücretli lisans gerekir.
- KK2 Türkçe karakterler (ğ ş ı İ ö ü ç) doğru basılır; dil `tr|en` (bilinmeyen = tr); tutar ve saat biçimi dile göre (TR `1.234,50`, saat Asia/Famagusta yerel).
- KK3 Kağıt: Slip (80 mm) ve A4; uzun içerik sayfalara bölünür, metin sütuna göre sarılır.
- KK4 Vardiya fişi `GET /api/v1/cage/shifts/{id}/slip.pdf?lang=` (`cage.shift:print`): açık vardiyada beklenen bakiyeler, kapalıda sayım/fark; imza satırları. Kasiyer adı yok, kimlik kısaltması basılır.
- KK5 Makbuz `POST /api/v1/cage/receipts.pdf?lang=` (`cage.receipt:print`): 1–50 satır, para birimi başına toplam (karışık toplanmaz), tutar > 0 ve 2 ondalık, desteklenen para birimi. Makbuz kaydedilmez (yalnız basım); kişisel veri alanı yok (isteğe bağlı kısa ad).
- KK6 Tüm sorgular tenant kapsamlıdır (vardiya tenant'a göre okunur); başka tenant'ın vardiyası 404.
## Not
Yeni şablon = `PrintDocument` üreten statik sınıf (strateji); renderer'a dokunulmaz. Otel faturası/makbuzu (Spec 061) kendi modülünde bu servise bağlanabilir.
