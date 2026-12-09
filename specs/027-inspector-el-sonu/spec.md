# Spec 027: Inspector el sonu rutini

Modül: GamingFloor · Ürün: S Plus · Durum: Taslak → uygulanıyor (03.12.2026)
Ekranlar: live.hands, live.devices (kararlar 9b: Inspector arayüzü, 9c: el sonu rutini, cihaz kuralı)

## Amaç
Inspector her el sonunda koltuğu seçer, oyuncunun chip değişimini (+/−) girer, tek dokunuşla kaydeder. Ortalama bahis ve
süre sistem tarafından hesaplanır; inspector bunları elle girmez. Yalnızca casinoya kayıtlı tablet/masa PC'si işlem yapar.

## Kabul kriterleri
- KK1: `live.devices:register` yetkilisi casino cihazı kaydeder: terminal kodu (`X-Terminal` değeri, 2-100 karakter, kiracıda benzersiz,
  `IP:` ile başlayamaz), tür (Tablet, TablePc). `live.devices:revoke` kaydı iptal eder (cihaz artık işlem yapamaz). Kayıt ve iptal denetime düşer.
- KK2: El sonu ve chip düzeltme işlemleri yalnızca kayıtlı ve etkin cihazdan yapılır; aksi halde `Floor.DeviceNotRegistered` (403).
  Kişisel cihaz (kayıtsız terminal, IP tabanlı terminal) reddedilir.
  Terminal adı (`X-Terminal`) serbest metindir ve taklit edilebilir; bu yüzden kimlik kanıtı cihaz sırrıdır: kayıtta sunucu rastgele sır
  (256 bit) üretir, yalnız SHA-256 özeti saklanır, sır kayıt yanıtında TEK SEFER gösterilir. İstemci sırrı `X-Terminal-Key` başlığıyla gönderir;
  sunucu terminal adını ve sırrı sabit zamanlı karşılaştırır. Eksik/yanlış sır reddedilir. `live.devices:rotate` sırrı yeniler (eski sır hemen
  geçersiz; yanıtta yeni sır tek seferlik), `revoke` cihazı kapatır. Başarısız deneme (terminal adı + neden, sırsız) `DeviceRejected` olarak
  denetime yazılır. Sır log, olay ve denetime girmez.
  Kural (sonraki işler): masa/slot dışı tüm komutlar cihaz doğrulamasında `DeviceGate`'i kullanır; terminal adına tek başına güvenilmez.
  Hız sınırı: sayaç (kiracı, terminal, kullanıcı) başına tutulur; art arda N yanlış denemeden sonra o kullanıcıya geçici kilit (`DeviceLocked` denetimi).
  Doğru sır kilitliyken de kabul edilir (kilit DoS aracı olmasın; sır 256 bit, tahmini pratik değildir). Not: sayaç süreç içidir;
  çok sunuculu kurulumda ortak depoya taşınmalıdır.
- KK3: `live.hands:record` ile süren bir rating'e el sonu girilir: bahis (masa limitleri içinde, 2 hane) ve chip değişimi (+ kazanç / − kayıp, 2 hane).
  Oyuncunun önündeki chip eksiye düşemez (`Floor.InsufficientChips`).
- KK4: Oyuncu masaya chip getirir/çekerse `live.hands:record` ile chip düzeltmesi (+/−, bahissiz) girilir; el sayısına ve oynanan miktara girmez.
- KK5: İstemci `RequestId` taşır (idempotency): aynı RequestId ve aynı içerik saklanan sonucu döner, farklı içerik `Floor.DuplicateRequestMismatch` (409).
- KK6: `live.rating:finish` yetkilisi rating'i el kayıtlarından bitirir: ortalama bahis = toplam bahis / el sayısı (2 hane, `AwayFromZero`),
  oyuncu sonucu = el değişimlerinin toplamı, süre = başlangıç–bitiş. El yoksa `Floor.NoHandsRecorded`. Teorik kazanç Spec 007 KK5 ile aynıdır.
- KK7: Rating başlarken isteğe bağlı koltuk (1-12; masada süren rating'ler arasında benzersiz) ve başlangıç chip'i girilir.
- KK8: Her kayıt `PlayerChipsChangedV1` olayı yayımlar (AuditContext, RequestId, bahis, değişim, önündeki chip). Finans oyuncu hesabı işlemini
  yalnızca `Kind = Hand` olaylarından türetir (Finance iç koduna GamingFloor dokunmaz). Eşzamanlı kayıtlar 409 döner.

## Kapsam dışı
Fill/credit (live.chips), plak bozdurma, Finance'in oyuncu hesabı tüketicisi (Finance tarafı), dealer rotasyonu.
