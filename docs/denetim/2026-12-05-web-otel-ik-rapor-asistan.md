# Web: otel, İK, rapor merkezi, asistan ekranları (2026-12-05, faz0/proje-paketi)

Kapsam: yalnız `clients/web`. `src/` (.NET) ve `docs/api/openapi-v1.json` dokunulmadı. `docs/durum.md` güncellenmedi.
Tipler `npm run gen:api` ile üretildi (en son commit `c66acf0` OpenAPI'sine göre).

## Commit'ler
| Commit | Grup |
|---|---|
| `a7fa9eb` | Otel (S Vista) ekranları |
| `df9811a` | İK ekranları |
| (bu commit) | Rapor merkezi ve asistan (aynı commit: ortak `routes.ts`, `tr.ts`, `en.ts` dosyaları) |

## Yapılan ekranlar
**Otel (`features/hotel`, `/otel/*`)**
- Oda tipi ve envanter: oda tipi tanımı, oda tanımı, oda listesi (oda tipine göre filtre).
- Rezervasyon liste (durum, oda tipi, giriş aralığı, imleçli sayfa) ve yeni talep (müsaitlik kontrolü `GET hotel/availability`).
- Rezervasyon detayı: onay/ret (dört göz değil, tek onay), misafir atama, giriş (oda seçimi, yalnız temiz/kontrol edilmiş odalar), çıkış, gelmedi, iptal.
- Folyo paneli (FolioId = ReservationId): kalem ekle, gece ücretlerini işle, tahsilat (nakit/kart/havale/ikram, depozito), iptal talebi, bekleyen iptal taleplerinde onay/ret.
- Misafir arama (en az 2 karakter) ve kayıt.
- Kat hizmeti panosu: oda listesi, durum geçişleri (temizliğe başla, bitir, kontrol).
- Bakım talepleri: liste (durum filtresi), açma, başlatma, çözme.
- SPA ve toplantı salonu: kaynak tanımı, rezervasyon (tarih aralığı), tamamla/iptal/gelmedi.

**İK (`features/hr`, `/ik/*`)**
- Personel listesi (durum, arama), işe alma (kimlik + ilk sözleşme), personel detayı: bilgiler, sözleşmeler, ruhsat/izinler, belge listesi ve belge yükleme (PDF/PNG/JPG, base64).
- İzin: liste (durum), talep, onay/ret.
- Vardiya: liste (tarih, personel), planlama, iptal; giriş-çıkış kayıtları (liste).
- Bordro: dönem oluşturma, onay (ayrı işlem), ödeme (ayrı işlem; yalnız onaylı dönem), satır dökümü.
- Avans ve kesinti: talep, onay/ret (ikinci kişi).
- Performans değerlendirmesi ve disiplin kaydı: liste ve kayıt.
- Kara liste ekleme/kaldırma, personel oyun yasağı ekleme/kaldırma.

**Rapor merkezi (`features/report-center`, `/raporlar/merkez`)**
- Rapor seçici: kasa, drop/hold, masa ve slot performansı, oyuncu değeri, host, F&B, muhasebe özeti, İK özeti, mutabakat farkları. Yalnız menüde görülebilen raporlar listelenir.
- Tarih aralığı zorunlu (başlangıç ≤ bitiş); sayfalama (50 satır).
- Dışa aktarım (CSV, Excel, PDF): talep, iş durumu yenileme, hazırsa indirme (blob).

**Asistan (`features/assistant`, `/asistan`)**
- Sohbet penceresi, oturum geçmişi (açma, silme), geçmişi temizleme (`assistant.history:purge`).
- Öneri kartı: onayla / reddet; "Asistan aracılığıyla" etiketi. Öneri türü etiketi sözleşmede enum olmadığı için ham değerle gösterilir.

## Ortak
- `shared/ui/ActionButton.tsx`: tek işlemlik düğme; her işlem kendi penceresinde, gerekçe kodu zorunlu.
- `shared/i18n/dynamicLabel.ts`: kod → metin yardımcısı (sözlükte yoksa kodun kendisi).
- Yeni sözlükler: `tr/en.hotel.ts`, `tr/en.hr.ts`, `tr/en.report.ts`, `tr/en.assistant.ts`.
- Menü grupları: `hotel`, `hr`, `assistant` (`routes.ts`).

## Eksik (sunucuda uç var, ekran yok ya da sunucuda uç yok)
- İK: aday takibi (`hr/recruitment/*`), bahşiş/tronc dağıtımı (`hr/tronc`), personel sonlandırma (`POST hr/employees/{id}/terminate`), fazla mesai (`hr/overtime`), elle giriş-çıkış düzeltmesi, sözleşme ve izin süresi uyarı listesi (`credential-alerts/run` yalnız tetikler; uyarı listesi ucu yok). Bordro sayfası `hr.payroll` ekran korumasıyla açılır; avans bölümünün listesi ayrıca `hr.advances` izni ister (sunucu 403 döner).
- Otel: vergi oranı teklifleri (`hotel/settings/tax`), housekeeping için ayrı pano ucu yok (oda listesi kullanıldı).
- Asistan: durak talepleri (`assistant/stay-requests`) ve iş kalemleri (`assistant/work-items`) ekranı yok. Araç çağrısı ayrıntıları API'de yok; `Tool` rolündeki mesajlar yalnız metin olarak gösterilir.
- Rapor: dışa aktarım iş listesi ucu yok; iş durumu yalnız o oturumda açılan talep için izlenir.
- **Sunucu uyarısı:** `GET hr/...` ve `hotel/...` listelerinde `nextCursor` / `nextBeforeAt` alanları kullanıldı; uydurma uç yok.

## Doğrulama
- `npm run gen:api`: tamam.
- `npx tsc --noEmit`: temiz.
- `npm run lint` (`--max-warnings=0`): temiz.
- `npm run test`: 50 dosya, 166 test geçti.
- `npm run build`: başarılı; yeni rotalar derlendi.
- Playwright ekran görüntüsü **alınmadı**: web istemcisinde demo veri kipi yok; panel OIDC girişi (Keycloak), API ve PostgreSQL gerektirir. Görsel doğrulama bu sebeple yapılmadı; sahip onayı öncesi yerel ortamda (`deploy/docker-compose.yml`) ekran görüntüsü alınmalı.

## Notlar
- `features/hr/api/hrService.ts` sorgu yardımcısında `as never` kullanıldı: openapi-fetch sorgu tipi, koşullu alanlarla birleştirilemiyor. Ad ve tipler OpenAPI ile aynı; ileride açık parametre nesnelerine dönülmeli.
- Yerel `faz0/proje-paketi` deposunda başka ajanların commit edilmemiş değişiklikleri (`src/`, `docs/api/openapi-v1.json`) korunmuştur; bu işlerde commit yapılmadı.
