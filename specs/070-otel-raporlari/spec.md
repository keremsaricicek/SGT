# Spec 070: Otel raporları (rapor merkezi)

Modül: Reporting + Hotel.Contracts (#14)

## Kabul kriterleri
- KK1: `IHotelReportQuery` (Hotel.Contracts) salt-okuma; tenant kapsamlı; aralık başına sabit sayıda sorgu; kişisel veri yok (rezervasyon no, oda tipi/numarası).
- KK2: Raporlar: `hotel-arrivals`, `hotel-departures`, `hotel-occupancy` (gün başına dolu/satılabilir, %), `hotel-revenue` (iş günü/tür/para birimi, brüt-vergi-net, düzeltmeler düşülmüş), `hotel-day-end` (gece denetimi kayıtları).
- KK3: Mevcut rapor kuralları: zorunlu aralık (en çok 93 gün, bugünden ileri değil), CSV/Excel/PDF dışa aktarım aynı tablodan.
- İzin: `report.hotel:view`.
