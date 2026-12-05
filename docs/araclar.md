# Kurulu ajan, skill, plugin ve MCP'ler

Hepsi proje düzeyindedir (depoyla gelir). Az ve işe yarar araç ilkesi: her araç her mesajda bağlam (token) harcar;
bir işi iki araç yapıyorsa biri kapatılır.

## Projeye özel ajanlar (`.claude/agents`)
- `code-rules-reviewer`: K1/K2 kod kuralları.
- `finans-denetci`: para/değer akışı (tutar, değiştirilemezlik, dört göz, eşzamanlılık, idempotency).
- `veri-sagligi-denetci`: migration, şema, indeks, tenant kapsamı, kişisel veri, saklama.

## Plugin'ler (`.claude/settings.json`)
- Disiplin: superpowers (plan → test → kod → inceleme), tdd-workflows.
- .NET: dotnet, dotnet-aspnetcore, dotnet-data, dotnet-test, microsoft-docs.
- Arayüz: frontend-design, interface-design; mobil: dart-flutter.
- İnceleme ve güvenlik: pr-review-toolkit, security-guidance; Trail of Bits static-analysis, insecure-defaults,
  differential-review, sharp-edges, property-based-testing.
- Token tasarrufu: context-mode (araç çıktısını bağlam dışında tutar), caveman (kısa yazışma).
- Tanım incelemesi: egm (Google Elephant-Goldfish; taze göz incelemesi).
- Veritabanı: postgres-best-practices (Supabase). Yük testi: grafana-k6 (Grafana).

Kapatılanlar (tekrar eden veya ilgisiz): compound-engineering, full-stack-orchestration, backend-development,
feature-dev, c4-architecture, ui-ux-pro-max, dotnet-artisan, dotnet-diag, code-review (yerleşik olanı var);
hesap düzeyindeki marketing, data, operations, product-management, engineering.

## Skill'ler
impeccable, design-taste-frontend, vercel-react-best-practices (`.claude/skills` ve `.agents/skills`), owasp-security,
graphify (kodu sorgulanabilir haritaya çevirir; CLI oturum başında kurulur, harita `graphify-out/`).
Arayüz denetimi (jakubkrehel/skills, MIT, 672ae44): better-interface, better-ui, better-layout, better-colors,
better-typography, better-accessibility, interface-review. Çelişkide `docs/kararlar.md` 9a kazanır (ör. köşe ≤3px, oval düğme yok).
Tasarım token'ları: style-dictionary (tek JSON → CSS, XAML, Dart). İkonlar: Microsoft Fluent UI System Icons (MIT).
Önerilmeyenler (21.11.2026): wpfui, tokens-studio, Lucide, Uno, ui-ux-pro-max, plugin87/ux-ui-agent-skills, awesome-cursorrules.
find-skills (vercel-labs/skills, MIT): yeni iş çıkınca hazır skill arar; `skills.sh` bu ortamda ağ engelli, arama GitHub üzerinden yapılır.
security-audit (cloudflare/security-audit-skill, MIT): çok aşamalı, doğrulamalı güvenlik denetimi (A9 ve para kodu için).
unslop-anything (erkamyaman/unslop-anything, MIT): yapay zekâ görünümlü arayüzü bulur ve düzeltir (web, mobil, Windows ekranları).
Üçü de 03.12.2026'da içerikleri okunarak kuruldu: yalnız yerel dosya işlemi, ağ/indirme/zararlı komut yok.
Kaldırılanlar: BMAD ve ccpm (Spec Kit + Superpowers ile aynı işi yapıyordu).

## Spec Kit
Şablonlar `.specify/templates`, betikler `.specify/scripts/bash`, komutlar `.claude/commands/speckit.*`.
Anayasa: `.specify/memory/constitution.md`.

## MCP sunucuları (`.mcp.json`)
playwright (ekranı görerek test), context7 (güncel kütüphane dokümanı), postgres (salt okuma, geliştirme veritabanı).
Kaldırılanlar: semgrep (CLI ile CI'da çalışır), serena, taskmaster-ai, figma (bağlanamıyordu veya gereksizdi).

## CI
`claude-review.yml`: PR'larda claude-code-action ile kural incelemesi (depo sırrı `ANTHROPIC_API_KEY` gerekir).
