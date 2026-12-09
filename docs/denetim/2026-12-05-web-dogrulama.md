# Web doğrulama ve eksik ekranlar (2026-12-05, faz0/proje-paketi)

Kapsam: yalnız `clients/web`. `src/` (.NET), `docs/api/openapi-v1.json` ve `docs/durum.md` dokunulmadı.
Önceki rapor: `docs/denetim/2026-12-05-web-otel-ik-rapor-asistan.md`.

## 1. Eksik ekranlar (eklendi)

Sunucu uçları `docs/api` içinde zaten vardı (commit `680f971`); önceki raporun "sunucu ucu yok" işaretleri yanlıştı.
Tipler `npm run gen:api` ile değil, **commit'li** spec'ten üretildi (`git show HEAD:docs/api/openapi-v1.json`). Çalışma ağacındaki spec'te başka bir ajanın yazmadığı `staff-payouts` uçları var; onlar bu işe dahil edilmedi. Üretilen `schema.d.ts` commit'liyle birebir aynı, değişmedi.

| Ekran | Rota | Uçlar | Not |
|---|---|---|---|
| Aday takibi | `/ik/aday` | `hr/recruitment/candidates` (liste, ekle, aşama, işe al, detay) | İşe al formu sözleşme alanlarıyla birlikte |
| Bahşiş (tronc) | `/ik/bahsis` | `hr/tronc` (liste, oluştur, onay, dağıtım detayı) | Katılımcılar UUID + ağırlık satırı |
| Personel sonlandırma | `/ik/personel/[id]` düğmesi | `hr/employees/{id}/terminate` | Yalnız durumu Aktif olan personelde |
| Fazla mesai | `/ik/fazla-mesai` | `hr/overtime` (liste, talep, onay) | |
| Durak talepleri | `/asistan/durak-talepleri` | `assistant/stay-requests` (liste, oluştur, onay) | Asistan kaynaklı talepler etiketli |
| İş kalemleri | `/asistan/is-kalemleri` | `assistant/work-items` (liste, tamamla) | Tamamlama gerekçe istemez (uç gövde almıyor) |

Menü: `shared/navigation/routes.ts` (`hr.overtime`, `hr.tronc`, `hr.recruitment`, `assistant.stay_requests`, `assistant.work_items`). Çeviri: `tr/en` `hr` ve `assistant` sözlükleri (`screen.*`, `hr.*`, `assistant.*`, `status.Done`). Yeni `hr.recruit.stage.*` anahtarları, çakışan `status.Applied` (tr.ts'te "Uygulandı") bozulmasın diye kullanıldı.

Hâlâ eksik (sunucu ucu yok ya da kapsam dışı):
- Sözleşme/izin süresi uyarı listesi: `credential-alerts/run` yalnız tetikler, liste ucu yok.
- Elle giriş-çıkış düzeltmesi: `hr/attendance/corrections` ucu var, ekran yazılmadı.
- Otel vergi oranı teklifleri (`hotel/settings/tax`) ve rapor dışa aktarım iş listesi: ekran yok.

## 2. Doğrulama

Ekran görüntüleri: **sahte API** (OpenAPI şemasından üretilen örnek veri, `docs/denetim/2026-12-05-web-dogrulama/` içinde kaynak betik yok; betik `scratchpad/v2/shoot-web.mjs`) + oturum enjeksiyonu, Next dev sunucusu `localhost:3100`. Gerçek veri, Keycloak ve PostgreSQL yok; metinler ve bazı kodlar örnek.

Teslim görüntüleri (koyu ve açık, en fazla 8):
- `otel-rezervasyon-detay-dark.png`, `otel-rezervasyon-detay-light.png`
- `ik-bordro-dark.png`, `ik-bordro-light.png`
- `rapor-merkezi-dark.png`, `rapor-merkezi-light.png`
- `asistan-sohbet-dark.png`, `asistan-sohbet-light.png`

Yeni ekranlar (vardiya, fazla mesai, bahşiş, aday, durak, iş kalemleri, sonlandırma dialogu) yalnız geliştirme aşamasında çekildi ve kontrol edildi; teslim sayısı sınırı nedeniyle eklenmedi.

Kontroller (koyu ve açık, 1440 ve 390 px): yatay sayfa taşması 0; köşe yarıçapı en fazla 3 px; konsol hatası yok (sahte veri kaynaklı anahtar uyarıları düzeltildi).

Düzeltilen taşmalar (görüntüden bulundu):
- Otel folyo tablosu panelin dışına taşıyordu: `DataGrid` artık `.grid-scroll` kapsayıcısında (yatay kaydırma panel içinde).
- Asistan geçmiş listesi: `Kaldır` düğmesi panel kenarında kesiliyordu: `.list` kuralı (madde işareti ve girinti yok, satır düğmeleri sıkışmıyor).

Komutlar: `npm run lint` temiz; `npm run typecheck` temiz; `npm run test` 50 dosya, 169 test geçti (yeni servis testleri eklendi); `npm run build` başarılı, yeni rotalar derlendi.

## 3. Skill incelemesi

- `unslop-anything` (review): detector bulgu vermedi. Ayrıntı: `docs/denetim/2026-12-05-web-dogrulama/unslop-review.md`.
- `better-interface`: alt alan incelemeleri (erişilebilirlik, düzen, tipografi, renk, ui) yapıldı. `better-writing` ve `better-motion` yüklenemedi (bu ortamda yok): **Not reviewed**.

### Bulgular (sıralı, sahip kararı gerektirenler işaretli)
- MEDIUM: Yeni ekranlarda kişi UUID'nin ilk 8 karakteriyle gösteriliyor (`00000000`); kimlik ayırt etmiyor. Sicil no/ad gerekli. **Sahip kararı.**
- MEDIUM: Bahşiş katılımcısı, fazla mesai personeli ve durak oyuncusu UUID elle giriliyor (izin formunun mevcut kalıbı). Personel/oyuncu seçici gerekir. **Sahip kararı.**
- MEDIUM: `dynamicLabel` sözlükte olmayan kodu anahtarın tamamıyla gösteriyor (`hr.recruit.stage.X`). Mevcut test (`ReservationsPage.test.ts`) bu davranışı kilitliyor; değiştirilmedi. **Sahip kararı.**
- LOW: Asistan sohbetinde oturum yokken boş durum metni yok.
- LOW: Aday aşaması düz metin; diğer durumlar rozet.
- LOW: Bahşiş listesinde seçili havuz işaretlenmiyor; dağıtım detayı açılınca odak taşınmıyor ve duyuru yok (öneri).
- LOW: Aynı tablodaki `Kaldır`/`Dağıtım`/`Mülakata al` düğmeleri satır bağlamı olmadan aynı adı taşıyor (öneri).
- Tetikleyici (HIGH) bulunmadı.

### Doğrulanmadı (Not verified)
- Render edilmiş kontrast oranları (renk ölçümü yapılmadı).
- Klavye ve ekran okuyucu geçişi, 200% zoom, gerçek veriyle taşma.
- Performans (profilleme yapılmadı).
- Sahte veriyle görüntülenen ekranların gerçek içerikle görünümü.

## 4. Açık kalanlar

- Yukarıdaki üç MEDIUM bulgu sahip kararı bekliyor.
- Çalışma ağacındaki başka ajan değişiklikleri (`src/`, `docs/api/openapi-v1.json` içindeki `staff-payouts`) bu işte commit'lenmedi.
