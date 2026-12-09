# Spec 035: Muhasebe otomatik yevmiye (olay → hesap eşleme, askı)

Modül: Accounting · Ürün: S Plus · Durum: Uygulandı (04.12.2026)
Ekranlar: accounting.mapping, accounting.suspense

## Amaç
Kasa, oyuncu hesabı, marker, comp ve F&B hareketleri integration event'lerden otomatik yevmiye üretir. Hangi olayın hangi
hesaplara yazılacağı bir eşleme tablosunda tutulur; eşleme değişikliği dört gözlüdür. Eşleşmeyen olay kaybolmaz, askıya düşer.

## Kabul kriterleri
- KK1: Kaynak anahtarı (`SourceKey`) olay türü + alt türden oluşur (ör. `marker.Approved`, `fb.cash_received`). Desteklenen anahtarlar
  listelenir (`GET /mappings/source-keys`). Tüketilen olaylar: Finance (PlayerAccountChangedV1 Approved, MarkerChangedV1 Approved/Repaid,
  CashCompPayoutChangedV1 Paid, VaultOperationChangedV1 Approved dış giriş/çıkış), Loyalty CashCompGrantedV1, F&B (FbCashReceivedV1,
  FbCompRedeemedV1, FbRoomChargeRequestedV1). Otel (S Vista) olayları gelince yeni tüketici sınıfı eklenir (eşleme tablosu aynı kalır).
  Kasa içi devirler (çekmece verme/iade, sayım, plaka değişimi, marker'ın oyuncu hesabı kopyası) muhasebe kaydı üretmez.
- KK2: Eşleme = kaynak anahtarı → borç hesabı, alacak hesabı, isteğe bağlı vergi oranı (0–100) ve vergi hesabı. Vergi oranı
  yapılandırılır, kodda sabit oran yoktur; oran varsa brüt tutar net + vergi olarak bölünür (yuvarlama: AwayFromZero, 2 hane).
- KK3: `accounting.mapping:propose` yetkilisi eşleme önerir (RequestId idempotent), `accounting.mapping:approve` yetkilisi
  (öneren olamaz) onaylar/reddeder. Onayda hesaplar yeniden doğrulanır (var, aktif). Anahtar başına en çok bir bekleyen öneri.
  Geçerli eşleme, o anahtarın en son onaylanan önerisidir. Öneri ve kararlar denetime düşer.
- KK4: Olay işlenirken eşleme varsa yevmiye yazılır (borç/alacak, para birimi tutarı, kur, TRY karşılığı); negatif tutar tarafları çevirir.
  Kayıt kimliği (olay kimliği + sıra) deterministiktir; aynı olay iki kez işlense de tek yevmiye oluşur (EfInbox + tekil indeks).
- KK5: Eşleme yoksa, hesap pasif/yoksa, TRY dışı kur yoksa veya dönem kapalıysa olay `suspense_items` kaydına düşer (neden ile);
  hiçbir olay kaybolmaz. Açık askı kayıtları listelenir (imleçli).
- KK6: `accounting.suspense:reprocess` yetkilisi açık kayıtları yeniden dener (en çok 100); başarılanlar "Resolved" olur ve yevmiye
  numarasına bağlanır. Dönem kapalıysa isteğe bağlı açık dönemde bir kayıt tarihi verilebilir.
- KK7: Otomatik kayıt `Source = Auto`; eylemi yapan olayın `Audit` bilgisi (kullanıcı, terminal, gerekçe, korelasyon) yevmiyeye yazılır.
- KK8: Askı kaydının tutar/para birimi/anahtarı değiştirilemez; yalnız Open → Resolved geçişi vardır (DB tetikleyicisi). Silinemez.

## Kapsam dışı
Varsayılan eşleme tohumu (muhasebeci belirler); vergi kurallarının yasal içeriği (sahip bildirene kadar oran yapılandırılır).
