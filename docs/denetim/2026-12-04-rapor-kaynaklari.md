# Rapor kaynakları gerçek veriye bağlandı — teslim notu, 05.12.2026

Dal: faz0/proje-paketi. `Unavailable*` adaptörleri kalktı (yalnız muhasebe/F&B/folio mutabakat tarafları "veri yok" kaldı).

## Yeni salt-okuma sorguları (her biri kendi modülünün Contracts + Infrastructure'ında)
| Rapor | Contracts arayüzü | Not |
|---|---|---|
| Oyuncu değeri | GamingFloor `IPlayerPlayQuery`, Loyalty `IPlayerLoyaltyReportQuery`, CasinoPlayer `IPlayerReportQuery` | ADT = teorik kazanç / oynanan iş günü; bahis = ort. bahis × el/saat × süre; puan oyuncunun ilk para birimi satırında (çift sayım yok) |
| Host | + Finance `IPlayerAccountReportQuery`, Identity `IUserNameQuery` | atanan oyuncu, ziyaret (oynanan gün), teorik, comp, tahsilat (marker geri ödeme) |
| Mutabakat drop tarafı | mevcut `IDailyCageQuery` akışları | drop = buy-in + marker |
| Masa performansı | GamingFloor `ITableHourlyQuery` | saat × masa × para birimi; tek sorgu |
| F&B | FoodBeverage `IFbReportQuery` | satış (kapanan adisyon, ters net), comp ödemesi, dönem sonu stok **miktarı** |
| Muhasebe | Accounting `IAccountingSummaryQuery` | mevcut `IReportReader` (RepeatableRead, dönem özeti) üzerinden mizan + gelir/gider |
| İK | HumanResources `IHrReportQuery` | departman kadro/devam/onaylı mesai/bordro net |

Hepsi tenant kapsamlı, [from, to) aralıklı, toplama SQL'de, tek RepeatableRead işlem; satır/gün başına sorgu yok (Reporting aralık başına sabit sayıda sözleşme çağrısı yapar).
Yeni indeksler (migration): `ix_ratings_tenant_finished_at` (GamingFloor), `ix_tabs_tenant_closed_at` + `ix_stock_movements_tenant_at` (F&B), `ix_overtime_tenant_work_date` (İK).
Yetki kontrolü: dışa aktarım durum/indirme/üretimde raporun kendi yetkisi yeniden denetlenir (yetki kalktıysa ExportNotFound / iş Failed).

## Sahibe soru: drop tanımı
Contracts'ta ayrı drop sayımı yok. Şimdilik **drop = oyuncu hesabı buy-in toplamı (nakit buy-in + marker verilen)**; çip satışı drop değil. Doğru mu, yoksa masa kutusu (drop box) sayımı mı kullanılacak?
Mutabakat "kasa ↔ drop" çifti: kasa = net çip akışı (satış − bozdurma), drop = buy-in + marker; ikisi doğası gereği farklı çıkabilir, tanım netleşince yeniden bakılmalı.

## Sınırlar
- Satış tutarı = adet × kayıtlı birim fiyat (KDV ayrımı yok). Comp tutarı ürün kırılımsız, tek satır. Stok değeri yok (maliyet verisi yok; miktar).
- Comp zamanı = istek zamanı (Granted/Approved). Para birimsiz kalemler "-" para birimiyle gelir.
- Muhasebe↔kasa, F&B↔muhasebe, F&B↔folio mutabakatı hâlâ "veri yok" (hesap eşlemesi/otel sözleşmesi yok).
- Ham SQL (AT TIME ZONE): yalnız GamingFloor iki sorgu ve İK devam sorgusu; parametreli. `veri-sagligi-denetci` toplu turda bakmalı (yeni indeks migration'ları dahil).
- Denetçi çalıştırılmadı (koordinatör toplu tur).
