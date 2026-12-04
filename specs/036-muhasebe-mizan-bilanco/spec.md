# Spec 036: Muhasebe mizan, bilanço, gelir tablosu

Modül: Accounting · Ürün: S Plus · Durum: Uygulandı (04.12.2026)
Ekranlar: accounting.trial_balance, accounting.balance_sheet, accounting.income_statement

## Amaç
Yevmiye defterinden tarih aralıklı, tutarlı (tek anlık görüntü) mali raporlar; para birimi bazında ve TRY karşılığıyla.

## Kabul kriterleri
- KK1: Mizan `from`–`to` (dahil) için hesap ve para birimi başına açılış (from öncesi), dönem borç, dönem alacak, kapanış bakiyesi
  ve TRY karşılığını verir. Toplam borç = toplam alacak (para birimi başına).
- KK2: Bilanço `asOf` tarihi itibarıyla Asset / Liability / Equity hesaplarını ve dönem net sonucunu (gelir − gider, `asOf`'a kadar
  biriken) ayrı satır olarak gösterir; para birimi başına Varlıklar = Kaynaklar (`IsBalanced`).
- KK3: Gelir tablosu `from`–`to` aralığında Income ve Expense hesaplarını, toplam gelir, toplam gider ve net sonucu verir (para birimi + TRY).
- KK4: Raporlar tek RepeatableRead (salt okunur) işlemde okunur; aralık en çok 5 yıl; `from > to` reddedilir; tarih SQL'de süzülür.
- KK5: Tüm sorgular tenant kapsamlıdır; TRY karşılığı satırlarda saklanan kayıt anı kurlarının toplamıdır (yeniden değerleme yok).
- KK6: İzinler `accounting.trial_balance:view`, `accounting.balance_sheet:view`, `accounting.income_statement:view`.
