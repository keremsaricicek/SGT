# Spec 068: Rezervasyon değiştirme, çoklu oda, garanti/depozito

Modül: Hotel (yapım listesi #11)

## Kabul kriterleri
- KK1: Değiştirme (tarih, oda tipi, kişi, fiyat planı) onaylı resepsiyon rezervasyonunu iptal eder ("Modified"), yeni rezervasyon açar ve `ModifiedFrom` ile bağlar; değer kayıtları (fiyat anlık görüntüsü, geceler) değişmez. Müsaitlik eski kayıt hariç denetlenir. Yeni kimlik idempotency anahtarıdır; aynı istek tekrarı etkisiz, farklı içerik çakışma.
- KK2: Folioda kayıt (depozito vb.) olan rezervasyon değiştirilemez (`ReservationHasFolioEntries`).
- KK3: Çoklu oda: 2-10 oda tek komutla, aynı tarih ve misafir; hepsi ya da hiçbiri; grup kimliği idempotency anahtarı; `MultiRoom` bağı.
- KK4: Garanti (None/Deposit/Card/Company), rezervasyon başına bir kez konur, değişmez. Depozitoda girişten önce folioda en az o tutarda (düzeltilmemiş) depozito olmalı (`DepositRequired`). Değiştirmede garanti yeni kayda kopyalanır.
- İzinler: `hotel.reservations:modify`, `guarantee`; çoklu oda `create`.
