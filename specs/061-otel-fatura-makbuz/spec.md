# Spec 061: Otel fatura ve makbuz

Modül: Hotel

## Kabul kriterleri
- KK1: Fatura yalnız kapalı folio için, folio başına tek; makbuz çözülmemiş nakit/kart/havale ödemesi için, ödeme başına tek.
- KK2: Numara tenant + seri (FAT-yıl, MAK-yıl) içinde boşluksuz artar; sayaç belgeyle aynı işlemde, paralel istekte de boşluk yok; başarısız istek numara tüketmez; DB tetikleyicisi doğrular.
- KK3: Belgeler değiştirilemez/silinemez; satırlar tür + KDV oranına göre gruplanır; PDF'e hazır veri `GET /invoices/{id}`.
- KK4: Aynı anahtar aynı belge; farklı içerik çakışma. İzin `hotel.invoices:issue|view`.
- Kapsam dışı: iptal/iade faturası, e-fatura entegrasyonu.
