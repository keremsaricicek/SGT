# Spec 037: İK personel kaydı, özlük dosyası, sözleşme ve süreli belge takibi

Modül: HumanResources · Ürün: S Plus · Durum: Tamamlandı (04.12.2026)
Ekranlar: hr.employees, hr.contracts, hr.documents, hr.credentials, hr.credential_alerts (kararlar 9f)

## Amaç
Personel bir kez kaydedilir, sözleşme geçmişi tutulur, özlük belgeleri şifreli saklanır, çalışma izni/vize/lisans/sertifika
bitmeden uyarı olayı çıkar. Gerçek kişisel veri repoya girmez; yalnızca sentetik veri.

## Kabul kriterleri
- KK1: `hr.employees:create` yetkilisi personel kaydeder: ad, soyad, doğum tarihi, uyruk (ISO 2 harf), kimlik belgesi türü ve numarası,
  isteğe bağlı telefon, işe başlama tarihi ve ilk sözleşme (pozisyon, bölüm, tür, para birimi, aylık brüt). 18 yaşından küçük kaydedilemez.
  İstemci `RequestId` verir (idempotency; PK tenant+id): aynı istek aynı sonucu döner, farklı içerikle 409.
- KK2: Aynı belge türü + numarası ile ikinci personel kaydedilemez (kör indeks).
- KK3: Her personele tenant içinde artan numara verilir (E000001). Belge no ve telefon şifreli; ekranda belge no son 4 hane.
- KK4: `hr.employees:edit` ad, soyad, telefon, uyruk ve belgeyi düzeltir (KK1/KK2 yeniden uygulanır). `hr.employees:terminate` işten çıkarır
  (tarih + gerekçe); çıkmış personele yeni sözleşme/belge/vardiya yazılmaz.
- KK5: `hr.contracts:define` yeni sözleşme ekler (geçmiş silinmez/değişmez, append-only); güncel sözleşme başlangıcı bugünden büyük olmayan en yenisidir.
  Para birimi TRY/EUR/GBP/USD, brüt > 0 ve en çok 2 ondalık.
- KK6: Özlük belgeleri (`hr.documents:upload|download|archive`): içerik şifreli dosya deposuna yazılır (kök `HumanResources:DocumentRoot` zorunlu),
  SHA-256 doğrulanır, her indirme denetime düşer, arşivde dosya silinmez.
- KK7: `hr.credentials:record` süreli belge kaydeder (tür: WorkPermit, Visa, License, Certificate; etiket, düzenleme ve bitiş tarihi).
  Yenileme yeni kayıttır; aynı tür için en geç bitiş tarihli kayıt güncel sayılır.
- KK8: `hr.credential_alerts:run` bitmesine 30/7/0 gün kalan (eşikler yapılandırılabilir) güncel belgeler için `StaffCredentialExpiringV1` yayımlar;
  (belge, eşik) başına en çok bir olay (ikinci çalıştırma etkisiz). Çıkmış personel için olay çıkmaz.
- KK9: Liste ve arama imleçlidir (numara sırası); filtre SQL'de; ad/soyad başlangıcı, numara veya belge (tam eşleşme) ile arama.
- KK10: Her adım `StaffChangedV1` (Actor, Terminal, ReasonCode, CorrelationId) ile denetime düşer; özet yalnız personel numarası içerir.

## Kapsam dışı
Fotoğraf, gerçek kimlik doğrulama, maaş dışı yan haklar.
