# SGT özellik kapsamı (06.12.2026)

Amaç: SGT; sektörde "casino yönetim sistemi" (slot + masa + kasa + oyuncu) ve "otel PMS" sınıfı ürünlerin yaptığı
işlerin tamamını, daha sade ve kurumsal biçimde yapsın. Kapsam **genel sektör bilgisinden** çıkarıldı; hiçbir rakip
ekranı/kodu/tasarımı referans alınmadı (CLAUDE.md, K kuralları).

**Doğrulama yöntemi:** durumlar `src/Modules/*/Sgt.Modules.*.Api` uçları, `Application` klasörleri, Identity
`ScreenCatalog.cs`, `clients/web/src/app/(panel)` sayfaları + `features/*/api` çağrıları ve `clients/windows` rotaları
grep ile tarandı (dal `faz0/proje-paketi`, 06.12.2026). Tahmin yok; "katalogda var, kod yok" ayrıca belirtildi.

**Gösterim:** Durum: **Var** / **Kısmi** / **Yok**. Önem: **K** kritik (satış engeli) · **Y** yüksek · **O** orta · **D** düşük.
UI: **W** web ekranı var · **Win** yalnız Windows istemcisi · **⚠ API** sunucu ucu var, ekran yok · **—** ikisi de yok.

---

## A. Casino

| # | Alan | Alt işlevler | Durum | Önem | Modül | UI |
|---|---|---|---|---|---|---|
| A1 | Slot muhasebesi ve sayaç | Makine tanımı/envanteri, sayaç okuma (elle, cihaz, dosya içe alma), sayaç farkı/devir algılama, düzeltme (4 göz), durum düzeltme, performans (win, hold, theo), uyarılar | Var | K | Slot, GamingFloor/Slots | W |
| A1a | ↳ Otomatik veri kaynağı | NEXIO adaptörü / SMIB (SAS/G2S) ile gerçek zamanlı sayaç; `SlotMetersReportedV1` tek giriş | Yok (sözleşme hazır, adaptör yok) | K | Slot (entegrasyon adaptörü) | — |
| A1b | ↳ Slot sayım mutabakatı | Sayaç drop'u ile sayılan nakit karşılaştırma, fark raporu | Yok | Y | Slot + Finance | — |
| A2 | Oyuncu kaydı ve kart | Profil, kimlik belgeleri, kart basma/iptal, tercih, host atama, doğum günü, geçmiş, konum | Var | K | CasinoPlayer | W (konum ⚠ API) |
| A3 | Oyuncu takibi / rating (masa) | Rating başlat/bitir/düzelt, el kaydı, ortalama bahis, theo, RFID ile oturtma, reddedilen eller | Var | K | GamingFloor/Ratings, Hands, Rfid | Win (başlat/bitir) + W (inspector, eller) |
| A3a | ↳ Slot oyuncu takibi | Kart takılı oturum (card-in/out), slot rating, slot puanı | Yok | Y | GamingFloor + Loyalty | — |
| A4 | Masa oyunları | Masa tanımı, açma/kapama, canlı chip takibi | Kısmi | K | GamingFloor/Tables | Tanım ⚠ API; aç/kapa Win; chip W |
| A4a | ↳ Fill / credit | Masaya chip doldurma/iade talebi ve onayı (katalogda `live.chips`, kod yok) | Yok | K | GamingFloor + Finance | — |
| A4b | ↳ Masa envanteri ve limitler | Açılış/kapanış envanteri, min/max bahis, masa win hesabı, dealer rotasyonu | Yok | Y | GamingFloor | — |
| A5 | Kasa / cage | Vardiya aç/kapa/say, nakit giriş-çıkış, chip satış/bozma, döviz, düzeltme (4 göz), vardiya özeti, kasiyer devri | Var | K | Finance/Cage | Win (vardiya) + W (devir) |
| A5a | ↳ Ana kasa (treasury) | Stok, dış giriş/çıkış, transfer, sayım, tutarlılık | Var | K | Finance/Treasury | W |
| A5b | ↳ Oyuncu hesabı / front money | Yatırma, çekme, plaket değişimi, el kaydı, indirim, mutabakat | Var | K | Finance/PlayerAccounts | W |
| A5c | ↳ Marker / kredi, kripto | Marker talep/onay/geri ödeme, kripto alım | Var | Y | Finance/Markers, Crypto | W |
| A5d | ↳ Kasadan diğer ödemeler | Personel ödemesi, otel tahsilatı kasaya | Var | O | Finance/StaffPayouts, HotelCash | ⚠ API |
| A6 | Sayım (drop count) | Masa drop kutusu sayımı, soft/hard count, sayım ekibi, fark ve onay (katalogda `live.drop`, kod yok) | Yok | K | GamingFloor + Finance | — |
| A6a | ↳ Drop/hold raporu | Rapor merkezi `drop-hold` | Kısmi (sayım verisi yok) | Y | Reporting | W |
| A7 | Jackpot / el ödemesi | Handpay kaydı + onay (katalogda `slot.jackpot`, kod yok), progressive jackpot, vergi kesintisi | Yok | K | Slot + Finance | — |
| A8 | TITO | Bilet basma/bozma, geçerlilik, süresi geçen bilet, bilet mutabakatı | Yok | Y | Slot + Finance | — |
| A9 | Bonus / promosyon / turnuva | Free play, promosyon kuponu, çekiliş, turnuva (kayıt, sıralama, ödül) | Yok | Y | Loyalty (yeni dilim) | — |
| A10 | Sadakat | Puan kazanma (rating'den), kurallar (4 göz), seviye (tier), puan düzeltme, son kullanma | Var | K | Loyalty | W |
| A10a | ↳ Comp | Comp talep/onay, doğrudan comp, comp politikası, nakit comp ödemesi | Var | K | Loyalty, Finance/CashComps | W |
| A11 | CRM / pazarlama | Host portföyü, doğum günü listesi | Kısmi | Y | CasinoPlayer, Loyalty | W |
| A11a | ↳ Kampanya | Segment, hedef liste, e-posta/SMS, kampanya sonucu | Yok | O | (yeni) Marketing | — |
| A12 | Kiosk | Oyuncu self-servis (puan, comp, kart bilgisi, bilet bozma) | Yok | D | Loyalty + Slot | — |
| A13 | Güvenlik / giriş kontrol | Giriş kontrolü (yaş, kısıtlama, kara liste), oyuncu kısıtlama/kendini dışlama, personel oyun yasağı, terminal anahtarları ve kilitleme | Var | K | CasinoPlayer/Entry, Restrictions, HR, GamingFloor/Terminals | W |
| A13a | ↳ Gözetim (surveillance) | Olay günlüğü, şüpheli oyuncu notu, kamera referansı, olay raporu | Yok | Y | (yeni) Surveillance veya Audit | — |
| A14 | Uyumluluk / raporlama | Denetim izi, günlük rapor, rapor merkezi + Excel dışa aktarma, hedefler | Var | K | Audit, Reporting | W |
| A14a | ↳ Resmi / AML | Resmi rapor (`report.official` katalogda, kod yok), eşik üstü nakit işlem bildirimi, vergi | Yok (sahip kuralı bekleniyor) | Y | Reporting + Finance | — |
| A15 | Makine bakım | Arıza kaydı, bakım aç/kapa, uyarı onayı | Var | Y | Slot/Incidents, Maintenance | W |
| A15a | ↳ Önleyici bakım, parça | Planlı bakım takvimi, yedek parça, makine taşıma geçmişi | Yok | D | Slot | — |
| A16 | Personel / vardiya | Çalışan, sözleşme, belge, yetkinlik, vardiya, puantaj, izin, fazla mesai, bordro, avans, kesinti, tronc, aday, performans, disiplin | Var | Y | HumanResources | W (aşağıdaki boşluklar hariç) |
| A16a | ↳ İK ekran boşlukları | Bordro oranları, bordro iptali, sicil kontrolü, belge uyarı çalıştırma, puantaj giriş/düzeltme, çalışan kartı, oyuncuya bağlama | Var | O | HumanResources | ⚠ API |
| A17 | F&B (casino içi) | Satış yeri, menü, adisyon, iptal (4 göz), stok, reçete, F&B nakit | Var | O | FoodBeverage, Finance/FbCash | W |
| A18 | Muhasebe | Hesap planı, yevmiye, ters kayıt, eşleme, askı, dönem, mizan, bilanço, gelir tablosu | Var | Y | Accounting | W (dönem yeniden açma onayı ⚠ API) |

## B. Otel (S Vista)

| # | Alan | Alt işlevler | Durum | Önem | Modül | UI |
|---|---|---|---|---|---|---|
| B1 | Rezervasyon | Oluşturma, onay, iptal, no-show, misafir atama, müsaitlik, casino kaynaklı talep | Kısmi | K | Hotel/Reservations | W (casino talebi ⚠ API) |
| B1a | ↳ Eksikler | Rezervasyon değiştirme (tarih/oda tipi/kişi), bekleme listesi, garanti/depozito kuralı, onay yazısı, çoklu oda | Yok | K | Hotel | — |
| B2 | Ön büro | Check-in (oda seçimi), check-out, no-show | Kısmi | K | Hotel/Reservations | W |
| B2a | ↳ Eksikler | Walk-in, oda değiştirme, upgrade, erken/geç çıkış, oda planı (tape chart), varış/ayrılış listeleri | Yok | K | Hotel | — |
| B3 | Kat hizmetleri | Kirli → temizlik → temiz → kontrol, arızalı oda | Kısmi | Y | Hotel/Operations | W |
| B3a | ↳ Eksikler | Görev atama/kat görevlisi, oda durum raporu, minibar, kayıp eşya | Yok | O | Hotel | — |
| B4 | Oda / fiyat / sezon / kısıt | Oda tipi (tek gece fiyatı), oda tanımı | Kısmi | K | Hotel/Setup | W (yalnız ekleme) |
| B4a | ↳ Eksikler | Fiyat planları, sezon/tarih aralığı fiyatı, hafta içi/sonu, çocuk/ek yatak, min konaklama, varışa/ayrılışa kapalı, tanım düzenleme/pasife alma | Yok | K | Hotel (yeni Rates dilimi) | — |
| B5 | Gece kapanışı | Gece ücreti işleme (elle, folio başına) | Kısmi | K | Hotel/Folios | W |
| B5a | ↳ Eksikler | Otomatik gece denetimi: tüm konaklamalara oda ücreti, no-show işleme, iş günü kapama, gün sonu raporları | Yok | K | Hotel | — |
| B6 | Folio / kasa / fatura | Masraf, ödeme, depozito, çoklu para birimi, ters kayıt (4 göz), F&B oda masrafı eşleştirme, otel tahsilatının kasaya aktarımı, vergi oranı (4 göz) | Kısmi | K | Hotel/Folios, Settings | W (eşleşmeyen masraf + vergi ayarı ⚠ API) |
| B6a | ↳ Eksikler | Fatura/makbuz kesme, folio bölme ve masraf aktarımı, şirket/acente hesabı (city ledger), alacak takibi | Yok | K | Hotel + Accounting | — |
| B7 | Grup ve paket | Grup bloğu (allotment), oda listesi, grup master folio, paket (oda+yemek), dahil hizmetler | Yok | Y | Hotel (yeni dilim) | — |
| B8 | Satış ve etkinlik | Hizmet kaynağı (spa, salon vb.) ve hizmet randevusu | Kısmi | O | Hotel/Operations | W |
| B8a | ↳ Eksikler | Şirket/acente kartı, sözleşmeli fiyat, toplantı/etkinlik salonu rezervasyonu, teklif | Yok | O | Hotel | — |
| B9 | Bakım | Bakım talebi aç/başlat/çöz, oda servis dışı | Var | Y | Hotel/Operations | W |
| B10 | Gelir yönetimi | Doluluk, ADR, RevPAR, tahmin (forecast), pickup, fiyat önerisi | Yok | O | Hotel + Reporting | — |
| B11 | Entegrasyonlar | F&B → oda masrafı (iç POS) | Kısmi | Y | FoodBeverage → Hotel | W |
| B11a | ↳ Kapı kilidi / oda kartı | Kart basma, iptal, kopya (karar: tek dış cihaz bağlantısı) | Yok | K | Hotel (adaptör) | — |
| B11b | ↳ Kanal yöneticisi / OTA, santral | Karar gereği santral/minibar yok; kanal bağlantısı henüz kararsız | Yok | D | — | — |
| B12 | Misafir profili / CRM | Misafir kaydı, arama, oyuncuya bağlama, casino comp konaklaması, konaklama talebi | Kısmi | Y | Hotel/Guests, Casino; Assistant | W |
| B12a | ↳ Eksikler | Profil düzenleme, tercih/not, geçmiş konaklama özeti, VIP işareti | Yok | Y | Hotel | — |
| B13 | Raporlar | Otel raporu rapor merkezinde yok (varış/ayrılış, doluluk, gelir, kasa, polis/misafir bildirimi) | Yok | K | Reporting + Hotel | — |

## C. Genel

| # | Alan | Alt işlevler | Durum | Önem | Modül | UI |
|---|---|---|---|---|---|---|
| C1 | Kullanıcı / rol | Kullanıcı ekle/pasife al/geri al, rol, rol şablonu, kullanıcıya izin/ret, yetki geçmişi, ekran kataloğu | Var | K | Identity | W |
| C1a | ↳ Lisans görünümü | Tesis lisansları (`admin.licenses`) | Var | O | Identity/Licensing | ⚠ API |
| C2 | Tanım / parametre yönetimi | Kur, finans ayarları, giriş kuralları, sadakat kuralları, comp politikası, hedefler, hesap planı, menü, satış yeri | Kısmi | K | Configuration, Finance, Loyalty, Reporting, FB | W |
| C2a | ↳ Pasife alma / düzenleme | Yalnız kullanıcı, hesap planı, menü kalemi pasife alınabiliyor. Oda tipi, oda, masa, satış yeri, hizmet kaynağı, makine (düzeltme dışı) için düzenle/pasife al yok | Kısmi | K | İlgili modüller | — |
| C2b | ↳ Ekransız tanımlar | Masa tanımı, otel vergi oranı, bordro oranları | Var | Y | GamingFloor, Hotel, HR | ⚠ API |
| C2c | ↳ Ortak kod listeleri | Sebep kodları, ödeme yöntemleri, belge tipleri, departman vb. için tek tanım ekranı | Yok | Y | Configuration | — |
| C3 | Yazdırma | Excel rapor dışa aktarma var; fiş/makbuz, folio/fatura, kasa vardiya raporu, oyuncu kartı, rezervasyon onayı baskısı yok | Kısmi | K | BuildingBlocks + modüller | — |
| C4 | Bildirim | Slot uyarıları, asistan iş kalemleri; genel bildirim merkezi (onay bekleyenler, eşik aşımı), e-posta/SMS yok | Kısmi | Y | (yeni) Notifications | Kısmi W |
| C5 | Çok dil / para birimi | TR/EN arayüz, TRY/EUR/GBP/USD, kur tablosu, çapraz kur | Var | K | BuildingBlocks, Configuration | W |
| C6 | Denetim izi / entegrasyon izleme | Audit arama, dead-letter yeniden işleme | Var | K | Audit, BuildingBlocks | W |
| C7 | Onay kutusu (4 göz) | Bekleyen onayların tek listede toplanması (şu an her ekranda ayrı) | Yok | Y | Identity/Panel + modüller | — |
| C8 | Mobil / Windows | Mobil salt görüntü; Windows yalnız kasa vardiya + masa + oyuncu | Kısmi | Y | clients | — |

---

## Öncelik sıralı yapım listesi (ilk 40, her satır tek iş paketi)

Sıra ölçütü: satış engeli (K) → para/değer güvenliği → UI boşluğu kapatma maliyeti. Model: para/değer, entegrasyon,
domain işi **Sonnet**; yalnız var olan uca ekran, tanım CRUD, rapor sayfası **Haiku**.

| # | İş paketi | Kapsam (madde) | Modül | Model |
|---|---|---|---|---|
| 1 | Masa fill/credit talep + onay + kasa etkisi | A4a | GamingFloor + Finance | Sonnet |
| 2 | Masa drop sayımı (sayım oturumu, sayım girişi, fark, 4 göz) | A6 | GamingFloor + Finance | Sonnet |
| 3 | Masa açılış/kapanış envanteri + masa win | A4b | GamingFloor | Sonnet |
| 4 | Handpay / jackpot kaydı + onay + kasa ödemesi | A7 | Slot + Finance | Sonnet |
| 5 | NEXIO adaptörü (`ISlotDataSource` → `SlotMetersReportedV1`) | A1a | Slot (adaptör) | Sonnet |
| 6 | Slot drop sayımı ve sayaç mutabakatı | A1b | Slot + Finance | Sonnet |
| 7 | Otel fiyat planı + sezon/tarih fiyatı + kısıtlar (min gece, CTA/CTD) | B4a | Hotel | Sonnet |
| 8 | Otomatik gece denetimi (oda ücreti, no-show, iş günü kapama) | B5a | Hotel | Sonnet |
| 9 | Fatura/makbuz kesme + numaralandırma | B6a | Hotel + Accounting | Sonnet |
| 10 | Folio bölme, masraf aktarımı, city ledger alacak hesabı | B6a | Hotel + Accounting | Sonnet |
| 11 | Rezervasyon değiştirme + çoklu oda + garanti/depozito kuralı | B1a | Hotel | Sonnet |
| 12 | Walk-in, oda değiştirme, upgrade, erken/geç çıkış | B2a | Hotel | Sonnet |
| 13 | Kapı kilidi adaptör arayüzü + oda kartı bas/iptal (sahte cihazla) | B11a | Hotel (adaptör) | Sonnet |
| 14 | Otel raporları (varış/ayrılış, doluluk, gelir, gün sonu) rapor merkezine | B13 | Reporting + Hotel | Sonnet |
| 15 | Yazdırma altyapısı (PDF şablon servisi) + kasa vardiya fişi | C3 | BuildingBlocks + Finance | Sonnet |
| 16 | Folio/fatura, rezervasyon onayı, oyuncu işlem makbuzu baskısı | C3 | Hotel, Finance | Haiku |
| 17 | Tanım düzenle/pasife al: oda tipi, oda | C2a | Hotel | Sonnet |
| 18 | Tanım düzenle/pasife al: masa, satış yeri, hizmet kaynağı | C2a | GamingFloor, FB, Hotel | Sonnet |
| 19 | Masa tanım ekranı (web) + masa aç/kapa web'de | A4, C2b | web/floor | Haiku |
| 20 | Otel vergi oranı + eşleşmeyen F&B masrafı web ekranları | B6, C2b | web/hotel | Haiku |
| 21 | Personel ödemesi + otel tahsilatı kasa ekranları | A5d | web/vault | Haiku |
| 22 | İK ekran boşlukları (bordro oranı, bordro iptali, sicil, puantaj girişi, kart, oyuncu bağlama) | A16a | web/hr | Haiku |
| 23 | Muhasebe dönem yeniden açma onayı + lisans görünümü ekranları | A18, C1a | web/accounting, permissions | Haiku |
| 24 | Ortak onay kutusu (tüm bekleyen 4 göz talepleri tek liste) | C7 | Identity/Panel + web | Sonnet |
| 25 | Ortak kod listeleri (sebep kodu, ödeme yöntemi, belge tipi) tanım ekranı | C2c | Configuration + web | Sonnet |
| 26 | Slot oyuncu takibi (card-in/out oturumu, slot puanı) | A3a | GamingFloor + Loyalty | Sonnet |
| 27 | TITO bilet yaşam döngüsü + mutabakat | A8 | Slot + Finance | Sonnet |
| 28 | Progressive jackpot tanımı ve seviye takibi | A7 | Slot | Sonnet |
| 29 | Resmi rapor + eşik üstü nakit işlem bildirimi (vergi kuralları gelince) | A14a | Reporting + Finance | Sonnet |
| 30 | Gözetim olay günlüğü + olay raporu | A13a | Audit (yeni dilim) | Sonnet |
| 31 | Grup bloğu (allotment) + grup master folio | B7 | Hotel | Sonnet |
| 32 | Paket fiyat (oda + yemek/hizmet) | B7 | Hotel | Sonnet |
| 33 | Misafir profili düzenleme, tercih, VIP, konaklama geçmişi | B12a | Hotel | Haiku |
| 34 | Bildirim merkezi (uygulama içi; eşik, onay bekleyen, uyarı) | C4 | (yeni) Notifications | Sonnet |
| 35 | Promosyon / free play (kupon, kampanya kuralı, kasa etkisi) | A9 | Loyalty + Finance | Sonnet |
| 36 | Turnuva (kayıt, giriş ücreti, sıralama, ödül) | A9 | Loyalty + Finance | Sonnet |
| 37 | Oda planı (tape chart) + varış/ayrılış listeleri ekranı | B2a | web/hotel | Haiku |
| 38 | Kat hizmetleri görev atama + oda durum raporu | B3a | Hotel | Haiku |
| 39 | Oyuncu konum ekranı + dealer rotasyonu | A2, A4b | web/players, GamingFloor | Haiku |
| 40 | Gelir yönetimi göstergeleri (doluluk, ADR, RevPAR, pickup) | B10 | Reporting + Hotel | Sonnet |

Sonraya bırakılanlar: kampanya/e-posta-SMS (A11a), kiosk (A12), önleyici bakım/parça (A15a), şirket/etkinlik satışı (B8a),
kanal yöneticisi (B11b, karar gerekiyor), minibar/kayıp eşya (B3a).

**Not:** 1–4, 6, 9–10, 15, 21, 27–28, 35–36 para/değer kodudur: `finans-denetci` + sahip onayı gerekir. 7–8, 11–12, 17–18 şema
değiştirir: `veri-sagligi-denetci`.
