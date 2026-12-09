# Spec 083: Gelir yönetimi göstergeleri

Modül: Reporting + Hotel.Contracts · İzin: `report.hotel:view` (mevcut) · Yapım listesi #40

## Kabul kriterleri
- KK1 `hotel-revenue-mgmt` raporu (gün, para birimi): satılabilir oda, dolu oda, doluluk %, oda geliri (net, vergi hariç), ADR = oda geliri / dolu oda, RevPAR = oda geliri / satılabilir oda. Bölme sıfıra karşı korumalı, 2 ondalık, MidpointRounding.AwayFromZero.
- KK2 `hotel-pickup` raporu (rezervasyon oluşturma günü, para birimi): rezervasyon sayısı, oda geceleri, rezerve oda geliri (oluşturma günü iş günü takvimiyle); iptal/red hariç.
- KK3 Hotel Contracts `IHotelReportQuery.Pickup` (tenant kapsamlı, tek sorgu, SQL'de süzgeç). Kişisel veri yok.
