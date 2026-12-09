# Spec 054: Otel/İK anonimleştirme ve belge imha işi (ADR-0010)

Modüller: Hotel, HumanResources, Assistant

## Kabul kriterleri
- KK1: Otel misafiri anonimleştirme: dört gözlü talep/onay, gerekçe + audit olayı; kişisel alanlar `ANON-<kısa kimlik>` ile geri döndürülemez değişir; kimlik ve folio bütünlüğü korunur. Folio/değer kayıtları silinmez.
- KK2: İK personel anonimleştirme: yasal asgari saklama süresi (yapılandırılır) dolmadan reddedilir; bordro kalemleri kalır.
- KK3: Belge imha işi: saklama süresi dolan serbest metin/kişisel alanlar (karar verilmiş `stay_requests.note` 24 ay) maskelenir; tekrar çalıştırma etkisiz, partiler halinde; değer kayıtları silinmez.
- KK4: UPDATE koruması yalnız bu komutun açtığı alanlarla sınırlıdır (tetikleyici); testi gerçek PostgreSQL'de.
