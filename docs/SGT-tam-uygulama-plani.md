# SGT Tam Uygulama Planı (casino + slot + otel)

Tarih: 06.12.2026 · Dal: `faz0/proje-paketi` · Hazırlayan: koordinatör (danışman görüşü)
Amaç: bugünkü SGT ile sahada tek başına çalışan, NEXIO/Advansys sınıfı bir casino + slot + otel sistemi arasındaki boşluğu
göstermek ve kalan işi aşamalara bölmek. `docs/SGT-tam-plan.pdf` (26.10, A–I aşamaları) büyük ölçüde geride kaldı;
bu belge onun yerine geçen güncel yol haritasıdır. Rakip ürünlerin ekranı/kodu kullanılmaz; yalnız genel sektör bilgisi.

## 0. Bugün neredeyiz (kısa)

- 14 modül, 51 spec bitti: yetki, denetim, oyuncu, kasa + ana kasa, marker/kripto, canlı oyun + inspector + RFID sözleşmesi,
  loyalty/comp, S Slot (sayaç, performans, arıza, uyarı), F&B (POS + stok), muhasebe, İK, otel (rezervasyon, folio,
  housekeeping, casino bağı), raporlar, asistan. Ekran kataloğunda ~130 ekran yetkisi var. Tam test yeşil.
- Eksik olan esas olarak: **cihazdan canlı veri**, **slotta oyuncu takibi**, **sayım odası**, **pazarlama**, **resmi raporlar**,
  **otelin ticari tarafı** (fiyat/sezon, gece denetimi, fatura, kapı kilidi), **üretime hazırlık** (yedek, izleme, yazdırma, bildirim)
  ve **istemciler** (mobil/Windows güncel değil). Demo yalnız gezip okuyor; gerçek işlem yapmıyor.

## 1. Boşluk tablosu

Önem: **Ş** = pilot için şart · **S** = sonra (pilot sonrası / satış için).

### Casino (S Plus + S Slot)

| Alan | Var mı | Eksik | Önem | Neden |
|---|---|---|---|---|
| Masa oyunu rating | Var | Rating denetimi (şişirilmiş rating uyarısı) sınırlı | S | Temel akış çalışıyor (spec 007, 027) |
| Slotta canlı oyuncu takibi / rating | Yok | Kart tak–çıkar oturumu, oturumdaki sayaç farkı → oyuncu bazlı oynanan/kazanç, puan | Ş | Slot oyuncusuna puan/comp verilemiyor; casino gelirinin büyük kısmı slot |
| Jackpot / el ödemesi (handpay) | Kısmen | Sayaçta jackpot var; el ödemesi kaydı, dört göz onay, kasadan ödeme, vergi kesintisi alanı yok | Ş | Ekran yetkisi (`slot.jackpot`) var ama iş akışı yok; para hareketi |
| Progressive jackpot / bonus havuzu | Yok | Havuz tanımı, artış oranı, kazanım kaydı | S | Cihaz verisi olmadan anlamlı değil |
| Promosyon / turnuva / bonus | Yok | Kampanya, kupon, slot/masa turnuvası, sıralama, ödül ödeme | S | Satışta beklenen, pilotta şart değil |
| Sayım odası (drop count) | Kısmen | Masa drop ekranı ve ana kasa sayımı var; slot kumbara/bill box sayımı, sayım ekibi, sayaç–sayım farkı yok | Ş | Gerçek gelir (win) sayımdan çıkar; mutabakatın temeli |
| TITO (fişli ödeme) | Yok | Fiş basım/okuma, geçerlilik, kasada bozdurma | S | Cihaz/SMIB kararına bağlı |
| SAS / G2S cihaz adaptörü | Yok | SMIB üreticisi sözleşmesi arkasında adaptör; sayaç + olay akışı `SlotMetersReportedV1`'e | Ş (S Slot için) | S Slot'un satış vaadi; donanım ortağı belli değil |
| NEXIO adaptörü | Yok | `ISlotDataSource` arkasında rapor/dışa aktarım okuma | S | Erişim belirsiz (sahip kararı) |
| Yasal / vergi / KKTC raporları | Yok | Günlük resmi rapor, vergi raporu, bağımsız denetim dökümü (`report.official` yer tutucu) | Ş | Lisanslı işletme bunsuz çalışamaz; kurallar mali müşavirden gelmeli |
| Güvenlik / gözetim kayıtları | Kısmen | Audit var; gözetim olay defteri, vardiya devir notu, kamera kayıt referansı, şüpheli davranış uyarısı yok | Ş | Fikir 3 ve 35; denetimde istenir |
| Bildirim / alarm | Kısmen | Slot uyarısı var; ortak bildirim merkezi, telefona/masaüstüne anlık bildirim, eşik ayarı yok | Ş | Fikir 10, 32, 33; müdür paneli için gerekli |
| Oyuncu kaybı tahmini, akıllı comp önerisi | Yok | Ziyaret düşüş uyarısı, teorik kayba göre comp tavanı | S | Değer katar, pilotta şart değil |
| Çoklu tesis (merkezi kart/rapor) | Kısmen | Tenant ayrımı var; tesisler arası oyuncu kartı ve konsolide rapor yok | S | İlk müşteri tek tesis olabilir |

### Otel (S Vista)

| Alan | Var mı | Eksik | Önem | Neden |
|---|---|---|---|---|
| Rezervasyon, check-in/out | Var | Grup/blok rezervasyon, erken/geç çıkış ücreti | S | Temel akış çalışıyor (spec 041–042) |
| Oda rack panosu | Kısmen | Ön büro listesi var; tarih × oda görsel pano, sürükle-bırak oda değişimi yok | Ş | Resepsiyonun ana ekranı |
| Kat hizmetleri | Var | Kat görevlisi iş listesi (mobil/tablet), kayıp eşya | S | Durum akışı var (spec 043) |
| Fiyat / sezon / kanal | Kısmen | Oda tipine tek gece fiyatı var; sezon, fiyat planı, indirim, min. konaklama yok; kanal yöneticisi yok | Ş (fiyat) · S (kanal) | Tek fiyatla otel satılamaz |
| Gece denetimi (night audit) | Kısmen | Gece ücreti yazma var; gün kapama, açık hesap kontrolü, gün sonu raporu, tarih ilerletme yok | Ş | Otel muhasebesi gün kapamaya dayanır |
| Fatura | Yok | Folio var; resmi fatura/numaralı belge, şirket hesabı (city ledger) yok | Ş | Misafire ve muhasebeye belge şart |
| Kapı kilidi / oda kartı | Yok | Cihaz bağımsız `IDoorLockEncoder` + marka adaptörü | Ş | Karar: S Vista'nın tek cihaz bağlantısı; marka belli değil |
| POS (restoran/bar/spa) → oda | Var | F&B odaya yazma var; spa/servis rezervasyonu var; eşleşmeyen kalem alacağı açık kalıyor | Ş (düzeltme) | Açık not (`fb.room_charge`) |
| Otel/İK anonimleştirme | Yok | ADR-0010'daki plan kodlanmadı | Ş | KVKK/kişisel veri |

### Genel

| Alan | Var mı | Eksik | Önem | Neden |
|---|---|---|---|---|
| Stok / satın alma | Kısmen | F&B stok + reçete + mal kabul var; tedarikçi, satın alma siparişi, onay, genel (F&B dışı) depo yok | S | Casino/otel genel sarf için |
| Vardiya planı | Var | Krupiye rotasyon planı ile bağ | S | İK vardiyası var (spec 038) |
| Fiş / yazdırma | Yok | Kasa fişi, marker, el ödemesi, folio/fatura çıktısı; termal yazıcı | Ş | Kasa işlemi kâğıtsız yürümez |
| Çok dil (TR/EN) | Kısmen | Web'de i18n altyapısı var; metinlerin EN karşılığı ve rapor çıktıları eksik | Ş | Karar: arayüz TR/EN |
| Yedek / izleme / IT paneli | Kısmen | `/health` var; otomatik yedek + geri yükleme denemesi, izleme, cihaz ayakta mı paneli, anahtar yenileme yok | Ş | Sahada veri kaybı kabul edilemez |
| Kesinti modu | Yok | Kasa sınırlı tutarla yerel çalışma + sonra eşitleme | S | Fikir 9; karmaşık, pilot sonrası |
| Muhasebe artıkları | Kısmen | Varsayılan hesap eşleme tohumu, dönem yeniden açma, kur farkı | Ş | 4 kalem askıda bekliyor |
| Mobil istemci | Kısmen | Salt görüntü uygulaması eski; yeni modüller, bildirim, inspector tablet arayüzü | Ş | Yönetici/host kullanımı |
| Windows istemci | Kısmen | Giriş, oyuncu, kasa, salon var; diğer modüller ve cihaz (RFID, yazıcı) bağlantısı yok | Ş | Karar: işlem yalnız casino PC'sinden |
| Demoda gerçek işlem | Yok | Senaryolu demo: oyuncu gelir → kasa → masa → comp → otel → gün sonu, uçtan uca yazarak | Ş | Satış ve sahip onayı için |
| Yük / güvenlik testi | Kısmen | k6 yük testi, sızma testi, yetki taraması | Ş | Pilot öncesi |

## 2. Aşama aşama plan

Her aşama yeni oturumda başlar; sonunda sahibin deneyeceği demo + Playwright ekran görüntüsü (koyu + açık) olur.
İP = iş paketi (yaklaşık bir spec). Spec numaraları 052'den devam eder.

| # | Aşama | İçerdiği iş paketleri | Bağımlılık | Aşama sonu demo | İP |
|---|---|---|---|---|---|
| T0 | Toparlama + gerçek demo | açık notlar (muhasebe eşleme tohumu, F&B alacak, anonimleştirme), `new-slice.sh` iskelet aracı, senaryolu demo (yazarak), demo verisi 7 güne yayılır, teknik lider onay paketi | yok | "Bir gece casino": oyuncu kaydı → kasa → masa → comp → oda → gün sonu, hepsi ekranda işlem | 6 |
| T1 | Casino para çekirdeği eksikleri | slot oyuncu oturumu + slot rating/puan, el ödemesi (handpay) + dört göz, slot sayım odası (drop count) + sayaç–sayım farkı, çapraz mutabakat (kasa ↔ drop ↔ muhasebe) | T0 | Slotta kart tak → puan kazan; jackpot el ödemesi kasadan çıkar; sabah fark listesi | 7 |
| T2 | Pilot altyapısı | fiş/yazdırma servisi, bildirim merkezi (eşikli alarm, telefona bildirim), gözetim olay defteri + vardiya devir notu, yedek/geri yükleme + izleme + IT paneli, anahtar yenileme, EN çeviri tamamlama | T0 | Kasa fişi basılır; eşik aşınca müdürün telefonuna bildirim; yedekten geri dönüş denenir | 8 |
| T3 | Otel ticari taraf | oda rack panosu, sezon/fiyat planı, gece denetimi (gün kapama), fatura + şirket hesabı, kapı kilidi adaptör sözleşmesi (sahte cihazla), kat görevlisi tablet listesi | T2 (yazdırma) | Resepsiyon: panodan oda ver, sezon fiyatıyla folio, gece kapama, fatura çıktısı | 7 |
| T4 | İstemciler | Windows: kasa/masa/slot/otel pencereleri + RFID okuyucu ve yazıcı köprüsü; mobil: yönetici paneli, host, bildirim, inspector tablet | T1, T2 | Casino PC'sinde Windows ile vardiya; telefonda canlı salon + bildirim | 8 |
| T5 | Cihaz verisi (S Slot sahada) | SMIB adaptör sözleşmesi, SAS adaptörü (ortak SMIB üzerinden), cihaz simülatörü, olay/kapı alarmları, TITO (karara bağlı), NEXIO adaptörü (erişim gelirse) | T1; sahip kararı (SMIB ortağı) | Simülatörden gelen canlı sayaçla salon haritası anlık değişir | 6 |
| T6 | Yasal + güvenlik | KKTC günlük resmi rapor, vergi raporu, bağımsız denetim dökümü, şüpheli davranış kuralları, puan/comp dolandırıcılık kontrolü | T1; mali müşavir bilgisi | Resmi rapor PDF/Excel çıktısı; şüpheli işlem uyarısı | 5 |
| T7 | Pazarlama + CRM | promosyon/kupon, slot/masa turnuvası, kampanya hedef listesi, oyuncu kaybı tahmini, akıllı comp önerisi, doğum günü otomasyonu | T1 | Turnuva aç → sıralama ekranı → ödülü kasadan öde | 6 |
| T8 | Genişleme + pilot | satın alma/tedarikçi, genel depo, çoklu tesis konsolidasyonu, kesinti modu, k6 yük + sızma testi, kurulum kılavuzu, pilot geçiş (veri aktarım şablonları) | T2–T6 | Pilot tesiste 1 hafta paralel çalışma | 7 |

Toplam: ~60 iş paketi. T3 ile T4 aynı anda yürüyebilir (farklı modül, 2 paralel ajan sınırı içinde).
Sıra mantığı: önce para ve gerçek gelir (T1), sonra sahada çalıştırma şartları (T2), sonra otel ve istemciler; donanım/yasal
bilgi bekleyen işler (T5, T6) bilgi gelene kadar sahte cihaz ve ayarlanabilir alanla hazırlanır.

## 3. Ajan atama kuralı

| İş türü | Model | Örnek |
|---|---|---|
| Para/değer kodu (kasa, ledger, chip, jackpot, comp, puan, folio, fatura, sayım) | **Sonnet** | el ödemesi, drop count, gece denetimi, fatura numaralandırma |
| Güvenlik/yetki, kişisel veri, anahtar yönetimi | **Sonnet** | bildirim yetkisi, anonimleştirme, anahtar yenileme |
| Migration / şema / sorgu performansı | **Sonnet** | yeni tablolar, append-only tetikleyiciler |
| Cihaz/protokol adaptörü, eşzamanlılık | **Sonnet** | SAS adaptörü, kapı kilidi, yazıcı köprüsü |
| UI: CRUD ekranı, liste/form, pano yerleşimi | **Haiku** | tedarikçi ekranı, sezon tanımı, rack görünümü (veri ucu hazırsa) |
| Tekrarlayan/basit iş | **Haiku** | EN çeviri, iskelet (`new-slice.sh`), tohum/demo verisi, test çoğaltma, doküman, Playwright görüntüleri |
| Koordinasyon, finans denetimi | Opus | aşama planı, bağlam paketi, `finans-denetci` kararı |

Kurallar:
- Bir İP hem para hem ekran içeriyorsa ikiye bölünür: önce Sonnet sunucu dilimi, sonra Haiku ekranı (OpenAPI'den tip üreterek).
- En çok 2 paralel ajan, her biri kendi modülünde; her ajana bağlam paketi (spec + 3–6 dosya + örnek dilim + kontrol listesi).
- Denetçiler (`code-rules-reviewer`, `finans-denetci`, `veri-sagligi-denetci`) **3 spec'te bir** ve her aşama sonunda; birleştirmeden önce mutlaka bir kez.
  Para İP'si içeren her 3'lü grup `finans-denetci`'den, migration içeren grup `veri-sagligi-denetci`'den geçer.
- Ucuz kontrol önce: build (uyarı=hata), mimari test, `security-audit`; LLM denetçi yalnız diff üzerinde.
- Para kodu teknik lider (sahip) onayı olmadan ana dala birleşmez; ekranlar sahibe `unslop-anything` + `better-interface` sonrası gösterilir.

## 4. Riskler ve sahibe ait kararlar

### Riskler

| Risk | Etki | Önlem |
|---|---|---|
| SMIB ortağı/protokol belirsiz | S Slot sahada canlı veri veremez | Simülatör + sözleşme önce; ortak gelince yalnız adaptör yazılır |
| Vergi/resmi rapor kuralları gelmedi | Lisanslı tesiste kullanılamaz | Alanlar ayarlanabilir; mali müşavir görüşmesi T6 öncesi |
| Onay bekleyen para kodu birikiyor | Ana dala birleşme gecikir, çakışma | Her aşama sonunda sade onay paketi (ne değişti, hangi testler) |
| Demo gerçek ortamda (Docker/Keycloak) denenmedi | İlk sunumda kırılma | T0'da temiz makinede kurulum denemesi |
| İstemci dağınıklığı (web, WPF, Flutter) | Üç kat ekran işi | Karar 2; tek tasarım token'ı ve OpenAPI'den üretim |
| Kullanım hakkı / token sınırı | Takvim kayar | Haiku ağırlığı, iskelet aracı, kısa raporlar |

### Sahibe ait kararlar (cevap biçimi: `1:B 2:A ...`; köşeli parantezdeki önerilen varsayılandır)

1. **Slot cihaz verisi için yol:** A) Hazır SMIB üreticisiyle anlaşma, SAS üzerinden [önerilen] · B) Önce yalnız NEXIO'dan okuma · C) Pilotta yalnız manuel/CSV.
2. **Casino PC'sinde operasyon istemcisi:** A) Web paneli (tarayıcı, kilitli mod) + cihazlar için küçük Windows köprüsü [önerilen] · B) Tam WPF Windows uygulaması · C) İkisi de tam.
3. **TITO (fişli ödeme) pilotta olsun mu?** A) Hayır, sonra [önerilen] · B) Evet.
4. **Otel kanal yöneticisi (Booking vb. bağlantısı):** A) Yok, fiyat elle girilir [önerilen] · B) Hazır kanal yöneticisi servisine bağlan (yeni dış bağlantı kararı gerekir).
5. **Fatura biçimi:** A) Numaralı basılı fatura, e-fatura sonra [önerilen] · B) Baştan e-fatura (KKTC uygulaması teyit edilmeli).
6. **Promosyon/turnuva önceliği:** A) Pilottan sonra (T7) [önerilen] · B) Pilottan önce.
7. **Bildirim kanalı:** A) Mobil uygulama içi + masaüstü bildirimi [önerilen] · B) Ek olarak SMS/e-posta (dış servis gerekir).
8. **Pilot tesis ve tarih:** A) Tek casino, otel sonra [önerilen] · B) Casino + otel birlikte · C) Henüz belli değil (planı T5'e kadar sürdür).

## 5. İlk 3 aşamanın detayı

### T0 — Toparlama + gerçek demo (6 İP)

| İP | İş | Model | Kabul |
|---|---|---|---|
| 052 | Muhasebe varsayılan hesap eşleme tohumu + askıdaki 4 kalemin işlenmesi; dönem yeniden açma (dört göz) | Sonnet | Askıda kalem 0; yeniden açma audit'li |
| 053 | F&B reddedilen oda kalemi alacağının kapanması; kapalı adisyon düzeltme yolu (ters kayıt) | Sonnet | Fark listesi boş; ters kayıt testli |
| 054 | Otel/İK anonimleştirme (ADR-0010) + belge imha işi | Sonnet | Saklama süresi dolan kayıt maskelenir; testli |
| 055 | `build/new-slice.sh` dilim iskeleti (komut, doğrulayıcı, endpoint, test) | Haiku | Yeni dilim 1 komutla derlenir |
| 056 | Senaryolu demo: 7 güne yayılan tohum + Playwright ile yazarak uçtan uca akış | Haiku | Demo betiği işlem yapar, 0 hata |
| 057 | Temiz makinede Docker/Keycloak kurulum denemesi + teknik lider onay paketi (015–051 para kodu özeti) | Sonnet | Kurulum kılavuzuyla tek seferde ayağa kalkar |

Denetim: 052–054 sonrası `finans-denetci` + `veri-sagligi-denetci` (tek tur). Demo: "Bir gece casino".

### T1 — Casino para çekirdeği eksikleri (7 İP)

| İP | İş | Model | Kabul |
|---|---|---|---|
| 058 | Slot oyuncu oturumu: kart tak/çıkar (manuel veya cihaz olayı), oturum sayaç farkı, `SlotSessionEndedV1` olayı | Sonnet | Oturum sonu oynanan/kazanç oyuncuya yazılır |
| 059 | Slot puan ve teorik kayıp: oturumdan loyalty puanı (mevcut kural motoru) | Sonnet | Kural değişince puan doğru; idempotent |
| 060 | El ödemesi (handpay/jackpot): kayıt → dört göz → kasadan ödeme → ledger; vergi kesinti alanı kapalı/ayarlanabilir | Sonnet | Onaysız ödeme yok; ledger dengeli |
| 061 | Slot sayım odası: kumbara/bill box sayımı, sayım ekibi, sayaç–sayım farkı, ters kayıtla düzeltme | Sonnet | Fark eşik üstünde uyarı; append-only |
| 062 | Çapraz mutabakat: kasa ↔ masa drop ↔ slot sayım ↔ muhasebe ↔ F&B ↔ folio sabah fark listesi | Sonnet | Fark listesi rapor + bildirim adayı |
| 063 | Ekranlar: slot oturum, el ödemesi, sayım odası, fark listesi (web) | Haiku | Playwright koyu/açık, yetki satırları kataloğa eklenmiş |
| 064 | EN çeviriler + demo tohumuna slot oturumu/sayım + test çoğaltma | Haiku | EN ekranlarda eksik metin yok |

Denetim: 058–060 sonrası ve 061–063 sonrası `finans-denetci`; migration için `veri-sagligi-denetci`. Para kodu onaya gider.

### T2 — Pilot altyapısı (8 İP)

| İP | İş | Model | Kabul |
|---|---|---|---|
| 065 | Yazdırma servisi: belge şablonu (kasa fişi, marker, el ödemesi, folio), PDF + termal yazıcı adaptör sözleşmesi | Sonnet | Fiş yeniden basımı audit'li, "kopya" ibareli |
| 066 | Bildirim merkezi: olaydan bildirim, eşik ayarı (dört göz), okundu takibi, anlık ekran güncellemesi | Sonnet | Eşik aşınca ilgili role bildirim düşer |
| 067 | Gözetim olay defteri + vardiya devir notu (append-only, rol bazlı görme) | Sonnet | Kayıt silinemez; ek kayıtla düzeltme |
| 068 | Yedek + geri yükleme denemesi, izleme (sağlık, gecikme, kuyruk), IT paneli (cihaz ayakta mı) | Sonnet | Geri yükleme betiği test ortamında geçer |
| 069 | Anahtar yenileme (terminal, kişisel veri, muhasebe kimlik anahtarı) + eski terminal key_hash | Sonnet | Yenileme sonrası eski veri okunur |
| 070 | Ekranlar: bildirim merkezi, olay defteri, IT paneli, yazdırma önizleme | Haiku | Playwright koyu/açık |
| 071 | EN çeviri tamamlama (tüm web ekranları + rapor başlıkları) | Haiku | Dil değişince TR metin kalmaz |
| 072 | Doküman: işletim kılavuzu (yedek, geri yükleme, yazıcı kurulumu) + demo güncelleme | Haiku | Kılavuzla yedekten dönüş yapılabilir |

Denetim: 065–067 sonrası `code-rules-reviewer` + `finans-denetci` (fiş/ödeme), 068–070 sonrası `veri-sagligi-denetci`; aşama sonunda `security-audit`.
