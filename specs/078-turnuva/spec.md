# Spec 078: Turnuva

Modül: Loyalty · Ekran: `loyalty.tournaments` (define, register, withdraw, score, approve_prizes; view) · Yapım listesi #36

## Kabul kriterleri
- KK1 Tanım: ad 1–100, giriş ücreti ≥ 0 (Money), en çok katılımcı 2–1000, ödül dağılımı yüzdeleri (1. 2. 3.…) toplamı ≤ 100. Durum: Registration → Running → Finished.
- KK2 Kayıt: oyuncu başına bir kez (RegistrationId idempotency); kısıtlı oyuncu kaydolamaz; dolu turnuvaya kayıt reddedilir; kayıt yalnız Registration durumunda. Giriş ücreti tahsilatı `TournamentEntryFeeCollectedV1` (Money, AuditContext) ile kasa etkisi olarak yayımlanır; geri çekilme iade olayı `TournamentEntryFeeRefundedV1`, yalnız başlamadan önce.
- KK3 Sıralama: puan girişi (Running), oyuncu başına puan tekil güncel; sıralama puana göre azalan, eşitlikte kayıt sırası.
- KK4 Bitiş: ödül havuzu = tahsil edilen ücretler toplamı × yüzde; ödüller hesaplanır (AwayFromZero 2 hane), dört göz: bitişi isteyen ≠ onaylayan. Onayda her ödül `TournamentPrizeAwardedV1` (Money) olay üretir; ikinci onay etkisiz hata (AlreadyDecided).
- KK5 Tenant kapsamı, serbest metin sınırı, DB CHECK.
## Uçlar
`/api/v1/loyalty/tournaments` (GET/POST) · `/{id}/start` · `/{id}/registrations` (POST, DELETE) · `/{id}/scores` · `/{id}/standings` · `/{id}/finish-requests` · `/{id}/finish-decision`
