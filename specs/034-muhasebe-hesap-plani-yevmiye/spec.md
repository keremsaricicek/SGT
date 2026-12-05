# Spec 034: Muhasebe hesap planı, yevmiye, ters kayıt, dönem kilidi

Modül: Accounting · Ürün: S Plus (lisans anahtarı) · Durum: Uygulandı (04.12.2026)
Ekranlar: accounting.chart, accounting.journal, accounting.reversal, accounting.period

## Amaç
Tek düzen hesap planı üzerinde, çok para birimli (TRY/EUR/GBP/USD), değiştirilemez bir yevmiye defteri tutulur.
Hata düzeltme yalnızca dört gözlü ters kayıtla yapılır; kapatılan dönem değişmez.

## Kabul kriterleri
- KK1: `accounting.chart:define` yetkilisi hesap tanımlar: kod (rakam, nokta ile alt hesap; ör. `100`, `100.01`), ad, tür
  (Asset, Liability, Equity, Income, Expense). Kod tenant içinde benzersizdir; alt hesabın üst hesabı vardır ve aynı türdedir.
- KK2: Tek düzen ana hesaplarının standart listesi `seed-standard` ile yüklenir; tekrar çalıştırma etkisizdir (var olanı bozmaz).
- KK3: Hesap silinmez; pasife alınır. Pasif hesaba yeni elle kayıt yazılamaz. Kod ve tür sonradan değişmez (DB tetikleyicisi).
- KK4: `accounting.journal:post` yetkilisi elle yevmiye kaydı girer: tarih, açıklama, en az 2 satır; satır = hesap, para birimi,
  taraf (Debit/Credit), tutar > 0 (2 ondalık). Her para birimi için borç toplamı = alacak toplamı (denge); aksi halde kayıt reddedilir.
- KK5: Satıra kayıt anındaki kur (Configuration `IExchangeRateQuery`, orta kur) ve TRY karşılığı yazılır; kur yoksa (TRY dışı) kayıt reddedilir.
- KK6: Yevmiye ve satırları append-only'dir (UPDATE/DELETE tetikleyiciyle reddedilir). Defter DB'de de dengelidir
  (yevmiye başına para birimi toplamı sıfır, en az 2 satır). Yevmiye numarası tenant içinde artan, boşluksuzdur.
- KK7: İstemci kimliği (JournalId) idempotency anahtarıdır: aynı istek aynı sonucu döner, farklı içerik `DuplicateRequestMismatch`.
- KK8: Düzeltme yalnız ters kayıtla: `accounting.reversal:request` yetkilisi orijinal yevmiyeye bağlı talep açar (tarih, gerekçe);
  `accounting.reversal:approve` yetkilisi (talep sahibinden farklı) onaylar. Onayda ters kayıt (satırlar işaret değiştirir) yazılır.
  Bir yevmiye en çok bir kez ters çevrilir; ters kayıt ters çevrilemez. Onayda dönem kilidi ve orijinal durum yeniden doğrulanır.
- KK9: `accounting.period:close` yetkilisi ay kapatır. Kapalı aya (kayıt tarihine göre) elle/otomatik/ters kayıt yazılamaz
  (uygulama + DB tetikleyicisi). Kapatma geri alınmaz (yeniden açma kapsam dışı).
- KK10: Listeler imleçlidir. Her adım (hesap, kayıt, talep, karar, kapanış) `Actor`, `Terminal`, `ReasonCode`, `CorrelationId` ile
  `AccountingChangedV1` olarak denetime düşer; kayıt olayı kullanılan kuru taşır.
- KK11: Açıklama alanına kişisel/sağlık verisi yazılmaz (alanda uyarı); oyuncu yalnız kimlikle anılır.

## Kapsam dışı
Cari, banka, demirbaş/amortisman, bütçe, e-fatura, bordro, dönem sonu kur değerleme (ayrı spec'ler); dönemi yeniden açma.
