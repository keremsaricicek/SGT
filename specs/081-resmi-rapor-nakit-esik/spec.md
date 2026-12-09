# Spec 081: Resmi rapor ve eşik üstü nakit işlem bildirimi

Modül: Reporting (+ Finance.Contracts sorgusu) · Ekranlar: `report.official` (view, mevcut), `report.official_settings` (propose, approve) · Yapım listesi #29

Vergi/eşik kuralları henüz gelmedi: tüm alanlar ayarlanabilir ve varsayılan KAPALIDIR.

## Kabul kriterleri
- KK1 Ayar: etkin (varsayılan false), para birimi başına nakit eşik (TRY/EUR/GBP/USD, boş = o para birimi izlenmez), vergi oranı % (0–100, boş = yok), vergi no (≤30). Değişiklik dört gözlü öneridir (öner/onayla ayrı izin); onaylanan en son öneri geçerlidir. Önerici onaylayamaz; aynı anda tek bekleyen öneri. RequestId idempotency (farklı içerik = 409).
- KK2 `cash-threshold` raporu: ayar kapalıysa boş; açıksa onaylı nakit giriş/çıkış işlemlerinden eşiğe eşit veya üstü olanlar (zaman, oyuncu no, tür, para birimi, tutar, eşik). Kişisel veri yok.
- KK3 `official-cash` raporu: iş günü/para birimi başına nakit giriş, nakit çıkış, eşik üstü işlem sayısı, vergi tabanı (= nakit giriş) ve vergi (taban × oran, oran yoksa boş); kurallar gelince taban tanımı güncellenir.
- KK4 Finance Contracts `ICashTransactionQuery` (tenant kapsamlı, tek sorgu, Take'li, SQL'de süzgeç).
- KK5 Her öneri/karar AuditContext taşır; tutar/oran ondalık, para birimi char(3).
## Uçlar
`GET /api/v1/reports/official-settings` · `GET .../official-settings/proposals` · `POST .../official-settings/proposals` · `POST .../official-settings/proposals/{id}/decision` · raporlar `GET /api/v1/reports/cash-threshold`, `/official-cash`
