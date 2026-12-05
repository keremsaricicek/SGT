# Düzeltme: İK / Finance / Accounting denetimi (2026-12-05)

Kaynak: `2026-12-05-denetim-finans-ik-asistan-rapor.md`. Hotel ve Assistant'a dokunulmadı.

## 1 (Yüksek) Bordro ödemesi/avans defterlenmiyor
- **Finance** (`StaffPayouts/`): `PayrollPaidConsumer` (para birimi başına net) ve `StaffAdvanceApprovedConsumer` bekleyen `staff_payouts` kaydı yazar
  (kimlik = SHA-256(tenant, tür, kaynak, para birimi); inbox + kayıt anahtarı çift teslimatı etkisiz kılar). Bozuk olay (para birimi, tutar, taşma) poison olmaz:
  `Rejected` + hata kodu, görünür. Ödeme `POST /api/v1/staff-payouts/{id}/apply`: `Cash` = kasiyerin açık vardiyası + çekmece yeterli
  (`CashierShift.PayStaff`, karşı hesap `StaffPayout`, ters çevrilemez); `Bank` = vardiya verilmez, banka ödemesi işaretlenir. Liste `GET /api/v1/staff-payouts`.
  Yeni izin: `cage.staff_payouts:apply|view`. Denetim olayı `StaffPayoutChangedV1`. Migration `StaffPayouts` (tek yönlü karar tetikleyicisi, nakitte çekmece işlemi
  ertelenmiş tetikleyici, silme yok).
- **Accounting**: `PayrollPaidPostingConsumer` (7 anahtar: maaş gideri, işveren SGK, kesintiler, bahşiş, avans mahsubu, diğer kesinti, net), `StaffAdvancePostingConsumer`,
  `TroncPostingConsumer`. Eşleme tohumu yok: eşleme yoksa askıya düşer. Tekrar kararı koşu/avans/havuz kimliğine bağlı.
- Bahşiş (tronc) Finance'te nakit çıkışı değildir (bordroyla ödenir, `TroncPay` net içinde); yalnız Accounting tüketir.

## 2 Ayrılan personel / tek kalem tüm koşuyu kilitliyor
- `PayrollCalculator`: sözleşmesi/çalışması o dönemde ve o para biriminde olmayan personelin avans/kesintisi satır açmaz; net<0 olan satırın avans/kesintisi
  satır bazlı ertelenir (koşu reddedilmez; yalnız oranlar tek başına negatif yaparsa `NegativeNet`). Ertelenenler `payroll_deferrals` (append-only) ve koşu görünümünde.
- Onaylı avans/kesinti için dört gözlü iptal: `PayrollItemCancellation` (`/api/v1/hr/payroll/cancellations`, izin `hr.payroll_cancellations`), kalan tutar kayda alınır
  (bordro dışı ayrı alacak), açık koşuya bağlı kalem iptal edilemez, onayda bayat talep reddedilir.
- Son maaş: işten çıkış ayı bordro ayıysa avansın kalan taksitleri tek seferde tahsil edilir (net sınırı aşılırsa ertelenir).
- Migration `PayrollDeferralsCancellations`.

## 3 Onayda yeniden denetim
`DecidePayrollRunHandler`: onayda personel/sözleşme girdisi yeniden okunur; işten çıkış, sözleşme bitişi veya brüt değişimi `Hr.PayrollStaffChanged` (409).

## 4 HR raporu
Yalnız ödenmiş koşular; bordrolu personel sayısı k'dan (varsayılan 5, `HumanResources:Report:MinGroupSize`, en az 2) az olan bölümler "(Diğer)"de birleşir;
birleşik grup da k'dan azsa net toplam verilmez.

## 5 Düşük
Avans ve bahşiş onay olayları `DeterministicEventId` kullanır. Export içerik temizliği her 10 dakikada, kuyruk dolu olsa da çalışır.

## Notlar
- Migration'lar yeni dosya olarak eklendi (yeni tablolar; mevcut migration'a dokunulmadı); `MigrationRollbackTests` Up→Down→Up'ı gerçek PostgreSQL'de dener.
- OpenAPI yeniden üretildi. `clients/web` değişiklikleri Hotel ajanına aittir, bu işte commit edilmedi.

## Güvenlik bulgusu: eşzamanlı "uygula" (çifte ödeme)

- StaffPayout ve FbCash: `MarkApplied` Pending değilse artık `ConcurrencyConflictException` (409) fırlatır; tüm birim (vardiya hareketi dahil) geri alınır.
- Uygulama başında ödeme satırı `SELECT ... FOR UPDATE` ile kilitlenir (`LockForApply`); `FinanceUnitOfWork.Commit` kilidi tutan transaction'ı yazımla birlikte tamamlar. İkinci istek bekler, güncel durumu okur (aynı istek: saklanan sonuç; farklı: 409).
- DB: `StaffPayout` ve `FbCashReceipt` türündeki her `cage_transactions` satırı, eşleşen Applied (Cash) kayıt olmadan yazılamaz (ertelenmiş kısıt tetikleyicisi; ilgili migration'lara yerinde eklendi, Down eşlendi).
- Nakit comp ödemesi: kayıt `xmin` ile izlenen varlık; eşzamanlı ikinci ödeme zaten 409 olur, sessiz geçiş yok; değişiklik gerekmedi.
- Testler: `StaffPayoutApiTests` (4 paralel uygula tek hareket, sahte hareket reddi), `FbCashApiTests` (sahte hareket reddi).
