# Devir notu (03.12.2026)

Yeni oturum önce bunu, sonra `CLAUDE.md` ve `docs/kararlar.md` bölüm 9a–9g'yi okur. Başka belge okumaz.

## GitHub'da durum (`faz0/proje-paketi`)
Biten ve gönderilen: tasarım dili + 14 web ekranı, mobil uygulama (salt görüntü), demo ortamı (spec 012), yatırımcı sunumu,
logo (`design/marka/`), kararlar belgesi, skill'ler (find-skills, security-audit, unslop-anything, better-*).

## Kaybolan iş (hiç gönderilmemişti; yeniden yapılacak)
- **Kasa kolu:** spec 015 ana kasa, 016 kasiyer devri, 017 OYUNCU HESABI (nakit/plak/chip, buy-in, el sonucu, cash-out, discount, mutabakat),
  018 marker + kripto kaydı. Denetçi bulguları `docs/para-kodu-kontrol-listesi.md` içinde.
- **Oyuncu kolu:** spec 020 geçmiş/host/konum araması, 021 belge yükleme, 022 doğrudan comp, 023 giriş kontrolü + `ICardReader`,
  024 kısıtlamalar, 025 loyalty kuralları, 026 tercih kartı + doğum günü. Mobil: comp talep/onay ekranları kaldırılacaktı.
- Salon (D) ve altyapı (izleme, tarama, anahtar yenileme, yedek, k6) yarımdı.

## Sıradaki işler (bu sırayla, tek ajan, Sonnet)
1. Oyuncu hesabı + kasa (015–018) → 2. oyuncu/comp/kısıtlama/giriş (020–026) → 3. inspector + canlı chip takibi + RFID adaptörü
→ 4. salon (D) → 5. F&B → 6. muhasebe → 7. İK → 8. otel → 9. asistan → raporlar/NEXIO.

## Sahip kararları bekleyen (varsayılan yanında)
- Discount tavanı %30, tesise göre ayarlanır mı? · tahsil edilemeyen marker silme (sonra)
- Kısıtlı oyuncunun sonuç kaydı: engelli (gevşetilebilir) · casino kara listesi girişte: yalnız uyarı
- Asgari yaş 21 (tesise göre 18/21) · host comp verebilir mi: evet (demo)
- Comp tavanları ve onay eşikleri: ben varsayılan koyarım, sahibe gösteririm.
Teknik lider sahiptir; para koduna onay ondan. RFID marka, NEXIO, vergi kuralları: sahip söyleyene kadar sorulmaz.

## Çalışma düzeni
Kurallar `CLAUDE.md` "Ajan ve kullanım hakkı kuralları". Sahip sade, kısa Türkçe ister; yatırımcı sunumu `docs/SGT-yatirimci-sunumu.pdf`.
