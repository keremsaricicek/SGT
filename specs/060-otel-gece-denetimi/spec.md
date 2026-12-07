# Spec 060: Otel gece denetimi (iş günü kapanışı)

Modül: Hotel

## Kabul kriterleri
- KK1: Tek komut iş gününü kapatır: girişli konaklamalara eksik oda ücreti geceleri iş gününe kadar yazılır; gelmeyen (no-show) rezervasyonlar işaretlenir; sonuç kaydı (`night_audits`) yazılır.
- KK2: Tekrar çalıştırma yeni kalem üretmez, kayıtlı sonucu `AlreadyClosed=true` ile döner.
- KK3: Gelecek tarih reddedilir; günler sırayla kapanır (son kapanış + 1).
- KK4: Büyük otelde 100'lük partiler; her parti kendi işleminde ve kilitle.
- Kapsam dışı: zamanlayıcı (komut dışarıdan tetiklenir).
