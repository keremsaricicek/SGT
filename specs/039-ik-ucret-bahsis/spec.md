# Spec 039: İK bordro, bahşiş (tronc), avans ve kesinti

Modül: HumanResources · Ürün: S Plus · Durum: Tamamlandı (04.12.2026)
Ekranlar: hr.payroll_rates, hr.payroll, hr.advances, hr.deductions, hr.tronc
PARA KODU: docs/para-kodu-kontrol-listesi.md baştan uygulanır. Prim/hedef yok.

## Kabul kriterleri
- KK1: Bordro oranları (fazla mesai çarpanı, gelir vergisi %, SGK işçi %, SGK işveren %, aylık saat böleni) hardcode değildir; `hr.payroll_rates:propose`
  önerir, ikinci kişi `approve` eder (dört göz, ayrı yetki kodları). Onaylı oran yoksa bordro oluşturulamaz (`RatesNotConfigured`). Oran 0–100, çarpan ≥ 1.
- KK2: Avans (`hr.advances:request|approve`): tutar > 0, taksit sayısı 1–24; dört göz; onayda `StaffAdvanceApprovedV1` (Finance/Accounting için) yayımlanır.
  Taksitler bordroda kesilir; kalan = tutar − (reddedilmemiş bordrolardaki kesintiler).
- KK3: Kesinti (`hr.deductions:request|approve`): dönem (yıl-ay), tutar > 0, gerekçe kodu; dört göz; onaylı kesinti o dönem bordrosuna girer.
- KK4: Bahşiş havuzu (`hr.tronc:create|approve`): gün, para birimi, toplam, katılımcı ağırlıkları; paylar en büyük kalan yöntemiyle 2 ondalığa dağıtılır, toplam tam eşit;
  saklanan paylar dönülür (yeniden hesap yok). Dört göz; onayda `TroncDistributedV1`.
- KK5: Bordro (`hr.payroll:create|approve|pay`): dönem başına tek etkin koşu (Pending/Approved/Paid); aktif sözleşmeli personel için
  brüt + onaylı fazla mesai (saatlik = brüt / saat böleni × çarpan) + onaylı bahşiş payı − avans taksiti − kesinti − vergi − SGK işçi = net (decimal, `MidpointRounding.ToEven`, 2 hane).
  Satırlar (personel, para birimi) başına; net < 0 ise 0'a çekilmez, koşu reddedilir (`NegativeNet`). Oluşturma ve onay farklı kullanıcı; onayda oranlar ve bağlantılar yeniden doğrulanır.
  Onaylı koşu değişmez; düzeltme yeni dönem kesintisi/ayarıyla. Reddedilen koşu bağlantıları serbest bırakır.
- KK6: Ödeme (`hr.payroll:pay`) onaylı koşuyu bir kez ödenmiş yapar ve para birimi başına toplamlarla `PayrollPaidV1` yayımlar (kullanılan oranlar + AuditContext dahil).
  Finance ve Accounting bunu ileride tüketir; bu modül onların koduna dokunmaz.
- KK7: Tüm kayıtlar tenant PK, append-only/karar-koruma tetikleyicileri, CHECK kısıtları; listeler imleçli; filtre SQL'de; concurrency xmin → 409.
- KK8: Her adım `PayrollChangedV1` ile denetime düşer (tutar yok, yalnız kimlik/dönem/özet).
