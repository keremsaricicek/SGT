# Para/değer kodu kontrol listesi

Her para, puan, comp, chip, marker, kasa kodu yazılırken **baştan** uygulanır. Denetçilerin tekrar tekrar bulduğu
sorunlardan çıkarıldı (kasa ve oyuncu kolları, 23–24.11.2026). Yazan ajan teslimden önce her maddeyi kendisi işaretler.

## Kayıt ve veritabanı
- [ ] Değer kaydı append-only (UPDATE/DELETE tetikleyicisi); testi gerçek PostgreSQL'de UPDATE ve DELETE'in reddedildiğini sınar.
- [ ] Denge kısıtı: para birimi başına hareket toplamı sıfır; hareketin en az bir satırı var; satır `tenant_id` = hareket `tenant_id`.
- [ ] Başlık (karar) tablosunda onaydan sonra tutar/vade/taraf alanları UPDATE'e kapalı (yalnız durum ve karar alanları, yalnız Pending'den çıkarken).
- [ ] CHECK: tutar > 0, oran 0–100, durum ve tür IN listesi, kaynak ≠ hedef, para birimi `char(3)` ve TRY/EUR/GBP/USD.
- [ ] İstemci kimlikleri (RequestId, MovementId, VisitId…) için PK `(tenant_id, id)`; çakışmada kaydı yeniden oku, aynıysa aynı sonucu dön, farklıysa `DuplicateRequestMismatch`.
- [ ] İdempotency anahtarı türler arası çakışmaz (her tür kendi tablosunda); tekrar istekte yeniden hesaplama yok, SAKLANAN tutar dönülür.
- [ ] Harici referans (kripto tx numarası vb.) kısmi UNIQUE `(tenant_id, ağ, referans) WHERE referans IS NOT NULL`.
- [ ] Listeler imleçli/sayfalı; filtre SQL'de, `Take`'ten ÖNCE (bellekte süzme yok).
- [ ] Bakiye/mutabakat sorguları tarih aralıklı ve tutarlı okumada (RepeatableRead); tüm geçmişi her çağrıda taramaz.
- [ ] Serbest metin alanlarında "kişisel/sağlık verisi yazmayın" uyarısı; silme/anonimleştirme listesinde.

## İş kuralı
- [ ] Dört göz hem OLUŞTURMADA hem ONAYDA: ikinci kişi farklı kullanıcı; onayda bakiye, limit, kısıt, kur yeniden okunur; yol (kaynak→hedef) onayda yeniden doğrulanır.
- [ ] Kısıtlı oyuncu: değer veren her işlem engelli (talep ve onayda); istisna açıkça yazılı ve testli (mevcut bakiyeyi nakde çevirme, marker geri ödemesi).
- [ ] Her nakit hareketi açık bir vardiyaya ve çekmeceye yazılır; kasa ↔ oyuncu hesabı ↔ masa mutabakatı tutar.
- [ ] Fiziksel değer (plak/chip/nakit) her zaman bir saklayıcıdan çıkar/girer (ana kasa, çekmece, masa); "havada" değer yok.
- [ ] Limit ve eşik: tek işlem tavanı, kullanıcı başına günlük toplam, eşik üstü ikinci onay (tesis ayarı, güvenli varsayılan).
- [ ] Kur/oran/limit değişikliği dört gözlü, ayrı yetki kodları (öner/onayla), denetime düşer.
- [ ] Düzeltme yalnızca orijinale bağlı, tek seferlik, dört gözlü ters kayıtla.
- [ ] Yuvarlama açık (`MidpointRounding`), ondalık hane sayısı doğrulanır, hesaplama `decimal`, `double` yok.
- [ ] Süre dolumu/toplu iş: deterministik anahtar, partiler halinde commit, aynı gün ikinci çalıştırma etkisiz.

## Denetim ve olay
- [ ] İstek, onay, red HER adımda: `Actor`, `Terminal`, `ReasonCode`, `CorrelationId` saklanır ve outbox olayı yayımlanır.
- [ ] Olay sözleşmesi baştan `AuditContext` + kullanılan oran/kur taşır (sonradan eklemek kırıcı).
- [ ] Olay, kayıttan doğrudan kurulur (zaman eşleşmesiyle tahmin yok).
- [ ] Nakit değer taşıyan her işlem (cashback comp, puan→nakit) Finance'e olay üretir.

## Kod düzeni
- [ ] Sınıf ≤5 bağımlılık; cihaz/vendor kodu yalnız Infrastructure adaptöründe; Contracts saf; modül sınırı yalnız Contracts.
- [ ] Yeni uç/izin Identity ekran kataloğunda kayıtlı; OpenAPI güncel; kırıcı değişiklik ADR'li.
- [ ] Eşzamanlılık testi: aynı anahtarla paralel istek, paralel onay; xmin/touch sayacı.
- [ ] Özellik testi: bakiye = hareketler toplamı (property testi).
