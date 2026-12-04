# Finans denetimi: Accounting + Finance FbCash (2026-12-04)
Karar: Hazır değil.

1. YUKSEK AccountingStore.cs:482-510 / ck_journal_lines (migration 20261204023108): denge yalniz para birimi basina; TRY karsiliklari satir basina yuvarlandigi icin TRY toplam borc!=alacak olabilir. Bilanco/mizan TRY tarafinda IsBalanced yok (ReportHandlers.cs:20-34,91-93). Duzeltme: TRY farki icin kur farki satiri veya TRY denge raporu/uyarisi.
2. YUKSEK AutoPoster.cs:36 + Consumers.cs:18-35: Find(id) kaynagi/Source'u kontrol etmez; ayni Id'li manuel yevmiye varsa otomatik kayit sessizce atlanir, askiya da dusmez, inbox islendi isaretler (gercek ama on kosul: kaynak olay Id'sini onceden bilmek; Id'ler Guid.NewGuid ve suspense/audit ekranlarinda gorunur, DeterministicId AccountingSupport.cs:46 anahtarsiz SHA256). Ayni yol: reversal Id = For(RequestId,0,"R") istemci Id'sinden turetilir; onceden manuel kayitla alinirsa onay 409'da kilitlenir (ReversalHandlers.cs:87). Duzeltme: AutoPoster yalniz Source==Auto && SourceEventId/Seq eslesirse atlasin; manuel Id'ler ayri alan; turetmede HMAC (tenant anahtarli) ve purpose tam; tekrar karari ux_journals_source_once (tenant,source_event_id,seq) UNIQUE'e dayansin, manuel/reversal icin de kaynak turu kisiti.
3. YUKSEK Consumers.cs:30 / SuspenseRecorder: desteklenmeyen para birimi (ornek JPY) Journal.Post'ta UnsupportedCurrency -> AccountInvalid sebebiyle askiya yazilir; ck_suspense_items_currency (migration:435) ihlali, olay 10 denemede dead-letter: askida olay kaybi. Duzeltme: para birimini Attempt basinda dogrula, ayri neden; suspense currency kisitini gevset veya ham deger sakla.
4. ORTA SuspenseHandlers.cs:20: yeniden deneme hep ilk 100 Open kaydi alir; cozulemeyen 100 kayit sonrakileri sonsuza dek bloke eder. Imlec/sayfalama ekle.
5. ORTA SuspenseHandlers.cs:33-37: Resolve basarisizsa Attempt'in yevmiyesi tracked'te kalir, baska kayitla commit olur; kayit Open kalir, sonraki denemede Id carpismasi 409. Basarisizlikta yevmiyeyi geri al.
6. ORTA Finance FbCashReceivedConsumer.cs:40: Money.Of desteklenmeyen para birimi/negatif tutarda firlatirsa Rejected yoluna ulasmaz; poison event/dead-letter, nakit gorunmez. Try ile Rejected kaydi yaz.
7. DUSUK Accounting FbCashPostingConsumer: tekrar karari yalniz EventId; PaymentId ile cift olay (farkli EventId) cifte kayit uretir. Finance PaymentId ile savunuyor, Accounting savunmuyor.
8. DUSUK Eslemesi degisince gecmis kayitlar bozulmaz (satirlar hesap kodunu saklar, dogru), ancak gecikmis olay yeni eslemeyle kaydedilir; olay anindaki eslemeyi kullanmak gerekir mi karar ver.

Olumlu: append-only/denge/donem/ters kayit tetikleyicileri DB'de, tek ters kayit unique, dort goz her iki akista, outbox+yevmiye+inbox ayni transaction.
Testler calistirilmadi.
