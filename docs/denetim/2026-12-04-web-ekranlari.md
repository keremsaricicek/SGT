# Web ekranları (faz0/proje-paketi, clients/web) — 04.12.2026

Eklenen ekranlar (hepsi ekran kodu yetkisiyle, TR/EN, her işlem ayrı pencerede, dört gözlü kararlar `DecisionForm` ile):
- Kasa: ana kasa (`/kasa/ana-kasa`, vault.stock), kasiyer devri (`/kasa/devir`, vault.transfer), nakit comp ödemesi (`/kasa/comp-odeme`, cage.comp_payout), oyuncu hesabı (`/hesap`, `/hesap/[id]`: buy-in, plak, cash-out, discount, discount/chip düzeltme kararı), mutabakat (`/mutabakat`), reddedilen el sonuçları (`/reddedilen-eller`, yeniden uygula), marker (`/marker`), kripto (`/kripto`).
- Loyalty: doğrudan comp + comp politikası (`/loyalty/comp`), kurallar (`/loyalty/kurallar`; öner/onayla/süre dolumu).
- Oyuncu: geçmiş, belgeler (yükle/indir/arşivle), kısıtlama geçmişi sekmeleri; giriş kontrolü (`/giris-kontrol`); aktif kısıtlama listesi (`/kisitlamalar`).
- Salon: inspector el sonu, tablet düzeni (`/inspector`; cihaz anahtarı yalnız sessionStorage, X-Terminal-Key), canlı chip (`/canli-chip`, 5 sn yenileme).
- Tesis ayarları (`/ayarlar/tesis`, settings.finance öner/onayla).

Ortak parçalar: `OperationForm/Dialog`, `DecisionForm`, `useCursorList`, `useRequestId` (idempotency), `PlayerLookupField`, `useMyShift`, `StatusBadge`, Fluent simgeleri eklendi.
Test: 34 dosya, 117 test yeşil; lint, typecheck, build temiz. API tipleri `npm run gen:api` ile.

Ekran görüntüsü kontrolü (ana kasa, hesap, inspector, marker; koyu+açık; sentetik): köşe ≤3px, oval düğme yok, genel arama yok; bulgu yok.
Bilinen sınırlar: cihaz kaydı/anahtar yenileme ekranı (live.devices), host ataması, tercihler, doğum günleri, el sonucu (account.hand) ve puan düzeltme web ekranı yapılmadı. Politika/kural önerisi için API liste ucu yok: öneri kimliği sayfada gösterilir, onaylayan kimliği girer. `docs/api/openapi-v1.json` Reporting ajanında değişiyor; schema.d.ts son commit anındaki haline göre üretildi.
