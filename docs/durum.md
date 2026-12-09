# Devir notu (09.12.2026)

Yeni oturum önce bunu, sonra `CLAUDE.md` ve `docs/kararlar.md` bölüm 9a–9g'yi okur. Başka belge okumaz.

## GitHub'da durum (`faz0/proje-paketi`)
Biten ve gönderilen: tasarım dili + 14 web ekranı, mobil uygulama (salt görüntü), demo ortamı (spec 012), yatırımcı sunumu,
logo (`design/marka/`), kararlar belgesi, skill'ler (find-skills, security-audit, unslop-anything, better-*).

## Yapıldı (03.12.2026, dal `faz0/proje-paketi`, hepsi gönderildi)
- Kod haritası `graphify-out/` (yalnız src).
- Kasa kolu: spec 015 ana kasa, 016 kasiyer devri, 017 oyuncu hesabı, 018 marker + kripto. Finans + veri denetimi yapıldı, bulgular kapatıldı
  (`docs/denetim/2026-12-03-*015-018.md`). **Teknik lider (para kodu) onayı bekliyor;** onaysız ana dala birleşmez.
- Oyuncu kolu 020–026, inspector/RFID/finans artıkları (019, 027–029), canlı salon (030), F&B (031–033), muhasebe (034–036, ADR-0009) ve web ekranları
  (kasa, oyuncu hesabı, inspector, canlı salon, yönetici paneli vb.) bitti; finans+veri denetimleri yapıldı, bulgular kapatıldı; tam test yeşil.
- Açık notlar: eski terminallerin key_hash'i boş (anahtar yenilenene kadar işlem yok); cihaz kilit sayacı süreç içi (çok sunucuda ortak depo);
  nakit comp eşikleri yer tutucu (25.000 / 500.000 TRY); belge imha süreci; zamanlayıcılar (doğum günü, puan son kullanma);
  asgari yaş ayarı dört gözsüz; kapalı F&B adisyon düzeltme yolu yok; muhasebe: varsayılan hesap eşleme tohumu yok (olaylar askıda),
  dönem yeniden açma + kur farkı yok, yasal saklama süresi mali müşavire açık; yeni yapılandırma `Security:AccountingIdKey` (üretimde yeni üret);
  web: bazı onay ekranlarında öneri liste ucu eksik.
- Para kodu için sahip 03.12'de "her şeye devam" dedi; teknik lider onayı ayrıca kayda geçecek.

## Eklenen (05.12.2026)
- Bitti: İK, otel (folio, casino comp), asistan, raporlar, web ekranları; finans + veri denetimleri yapıldı, bulgular kapatıldı (`docs/denetim/2026-12-05-*`), ADR-0010 (anonimleştirme/saklama/yedek). Tam test yeşil.
- Açık: otel/İK anonimleştirme kodu yok (ADR'de plan); reddedilen eşleşmeyen F&B kaleminin `fb.room_charge` alacağı kapanmıyor; web'de bazı UUID gösterimi + "ada göre seç" uçları; 2 eski Designer.cs.
- Sıradaki: uçtan uca demo, mobil/Windows güncelleme, raporlar/NEXIO, altyapı (izleme, yedek, anahtar yenileme, k6).

## Eklenen (06.12.2026)
- Bitti: S Slot (sunucu + web + veri denetimi + düzeltmeler, spec 051), S Plus↔S Vista akıcı geçiş (tek oturum, çapraz bağlantı), seçim/lisans uçları, İK çalışan arama, tam demo (`build/demo.sh`, `docs/demo-kilavuzu.md`, Showcase tohumu, Playwright 36/36). Tam test yeşil.
- Açık: demo Docker/Keycloak ile kendi makinede doğrulanmadı; demo senaryosu yalnız gezip okuyor; 4 muhasebe kalemi askıda (eşleme yok); F&B/otel/İK demo kayıtları 7 güne yayılmıyor; Slot ara migration Designer dosyaları eski (yalnız görsel); mobil/Windows güncellenmedi; Slot finans denetimi (drop alanı olayda yok) yapılmadı.
- Sıradaki: mobil + Windows, rapor/NEXIO, altyapı (izleme, yedek, anahtar yenileme, k6), teknik lider onayı.

## Plan (06.12.2026)
- Tam uygulama planı: `docs/SGT-tam-uygulama-plani.md` (T0–T8, ~60 iş paketi). Uygulama Sonnet, basit/tekrarlayan işler Haiku; plan danışmanı Opus (Fable hakkı bitmişti). Sahip kararları (8) planın 4. bölümünde, varsayılanlarla ilerlenir.

## Eklenen (09.12.2026)
- Bitti (sunucu + web): masa fill/credit/drop/envanter, handpay/jackpot, slot sayım odası, slot oyuncu oturumu/puan, NEXIO adaptörü, TITO, progressive jackpot, otel (fiyat/sezon, gece denetimi, fatura, folio bölme, cari, ön büro, kapı kilidi, grup, paket, kat hizmetleri, raporlar, misafir profili), yazdırma (PDF), ortak onay kutusu, kod listeleri, bildirim merkezi, promosyon/free play, turnuva, dealer rotasyonu, promosyon nakdi. Tam test yeşil.
- Plan: `docs/SGT-tam-uygulama-plani.md`, `docs/ozellik-kapsami.md` (40 maddelik yapım listesi; kalan: #29 resmi rapor, #30 gözetim, #40 gelir yönetimi, sonraya bırakılanlar).
- Açık: gece denetimi zamanlayıcısı yok; fatura iptal/iade yok; TITO eşiği sabit 5.000; cihazdan otomatik bilet yok; onay kutusu yalnız Finance+Slot; demo senaryosu yeni özellikleri kapsamıyor; mobil/Windows güncellenmedi; para kodu için aşama sonu finans denetimi + teknik lider onayı bekliyor.

## Hız ve hak kuralları (05.12.2026, sahip)
- Ekran/web ve tekrarlayan işler **Haiku**; kod, para ve güvenlik işleri **Sonnet**. Her ajan dar tek iş (tek modül/ekran grubu).
- Paralel ajan: eko mod 2 (sahip "hak bitmiyorsa 4" diyebilir). Sınır dolunca ajanlar `SendMessage` ile devam ettirilir.
- Güvenlik taraması bulguları çalışan ajana iletilir, ayrı tur açılmaz.

## Sıradaki işler (bu sırayla, tek ajan, Sonnet)
1. (bitti: 015–029) → (bitti: salon, F&B, muhasebe) → 7. İK → 8. otel → 9. asistan → raporlar/NEXIO.

## Sahip kararları bekleyen (varsayılan yanında)
- Discount tavanı %30, tesise göre ayarlanır mı? · tahsil edilemeyen marker silme (sonra)
- **Yeni:** inspector el sonucuna dört göz istenir mi? (şimdilik yok; yalnız masa stoğu kontrolü + eşik üstü uyarı olayı)
- Kısıtlı oyuncunun sonuç kaydı: engelli (gevşetilebilir) · casino kara listesi girişte: yalnız uyarı
- Asgari yaş 21 (tesise göre 18/21) · host comp verebilir mi: evet (demo)
- Comp tavanları ve onay eşikleri: ben varsayılan koyarım, sahibe gösteririm.
Teknik lider sahiptir; para koduna onay ondan. RFID marka, NEXIO, vergi kuralları: sahip söyleyene kadar sorulmaz.

## Token tasarrufu ve hızlı bitirme (ince ayar; sahip önceliği)
1. **Kod haritası** `graphify-out/` hazır (03.12). Her ajan önce onu kullanır.
   Her ajan promptuna: "önce `graphify-out/GRAPH_REPORT.md`/`graphify query` ile yeri bul; yalnız dokunacağın dosyaları `offset/limit` ile oku; klasör tarama yok."
   Büyük iş bitince `/graphify . --update` ile haritayı yenile ve commit et.
2. **Bağlam paketi:** her ajan promptu = hedef spec yolu + dokunacağı 3–6 dosya + 1 örnek dilim yolu + kontrol listesi yolu. Başka okuma yok.
3. **Üretim:** tekrarlayan dilimi (komut + doğrulayıcı + endpoint + migration + test) `build/new-slice.sh` ile iskeletle; ajan yalnız iş kuralını yazar. (Yazılacak, ilk iş paketinde.)
4. **Ucuz kontrol önce:** `dotnet build` (uyarı=hata), mimari testler, `security-audit`/semgrep; LLM denetçi yalnız para mantığına, diff üzerinde, Sonnet ile, 3 spec'te bir.
5. **Çıktı kısa:** test çıktısı `| tail -n 15`; ekran görüntüsü yalnız iş sonunda ve en çok 4 adet; ajan raporu ≤150 kelime, ayrıntı `docs/denetim/*.md`.
6. **Hız:** en çok 2 paralel ajan, bağımsız modüllerde; her adımdan sonra commit + push; her iş paketi yeni oturum.
7. **Skill kullanımı:** para/yetki kodu birleşmeden önce `security-audit`; ekranları sahibe göstermeden önce `unslop-anything` + `better-interface`
   (köşe ≤3px, oval düğme yok kuralı geçerli); yeni araç lazım olursa `find-skills` (skills.sh ağ engelli, GitHub araması).

## Sahibin istediği çıktı biçimi
- Sade, kısa Türkçe; "durum ne" denince en çok 8 satır: bitti / yarım / sıradaki / sizden beklenen.
- Karar sorusu: çoktan seçmeli (harfli); sahip `13:AC` gibi cevaplar. Uyan şık yoksa yanına not yazar.
- Plan çıktısı: adım listesi + kabaca süre + neyin kimde beklediği. Süre tahmini kullanım sınırı beklemesini içerir.
- UI: Playwright ekran görüntüsü (koyu + açık) ile sunulur; kurumsal, yoğun, klasik masaüstü düzeni; genel arama yok; her işlem ayrı pencere.
- Belge/PDF: kurumsal kimlik (logo `design/marka/`, marka yeşili #29A28F, koyu zemin), tıklanabilir içindekiler; yatırımcıya dönük belgede ajan/test/iç süreç anlatılmaz.
- Para kodu: sahibe sade özetle sunulur, onayı (teknik lider) alınmadan ana dala birleşmez.

## Çalışma düzeni
Kurallar `CLAUDE.md` "Ajan ve kullanım hakkı kuralları". Sahip sade, kısa Türkçe ister; yatırımcı sunumu `docs/SGT-yatirimci-sunumu.pdf`.
