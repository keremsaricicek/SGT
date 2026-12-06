/**
 * Demo senaryosu (S Plus + S Slot + S Vista): giriş → oyuncu kartı → buy-in/masa → slot sayaç → comp → S Vista folio →
 * muhasebe → günlük özet. Gerçek API ve gerçek (sentetik) demo verisi kullanılır; API taklit edilmez.
 *
 * Ön koşul: demo ayakta (build/demo.sh up) ya da API + web yerelde çalışıyor.
 * Kullanım: node scripts/demo-scenario.mjs [webUrl=http://localhost:3000] [çıktı klasörü]
 * Ortam:
 *   SGT_API_URL       API adresi (varsayılan http://localhost:5080)
 *   SGT_OIDC_AUTHORITY / SGT_OIDC_CLIENT_ID   web derlemesindeki değerlerle aynı
 *   SGT_DEMO_TOKEN    hazır erişim token'ı (yoksa Keycloak şifre akışı: SGT_DEMO_USER + SGT_DEMO_PASSWORD, ardından
 *                     sahte yayıncı için SGT_FAKE_OIDC=http://127.0.0.1:8099)
 * Çıktı: en çok 8 görüntü (4 ekran × koyu/açık) ve senaryo özeti (stdout).
 * Playwright projeye bağımlılık değildir; ortamda kurulu olmalıdır.
 */
import { mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

const require = createRequire(import.meta.url);
const { chromium } = require("playwright");

const BASE = process.argv[2] ?? "http://localhost:3000";
const OUT = process.argv[3] ?? fileURLToPath(new URL("../../../docs/denetim/2026-12-05-demo/", import.meta.url));
const API = process.env.SGT_API_URL ?? "http://localhost:5080";
const AUTHORITY = process.env.SGT_OIDC_AUTHORITY ?? "http://localhost:8080/realms/sgt";
const CLIENT_ID = process.env.SGT_OIDC_CLIENT_ID ?? "sgt-web";
const TENANT = process.env.SGT_TENANT_ID ?? "00000000-0000-0000-0000-0000000000a1";
const MANAGER = "00000000-0000-0000-0000-000000000003"; // demo "mudur" (Casino müdürü + Genel Müdür rolü)
mkdirSync(OUT, { recursive: true });

async function accessToken() {
  if (process.env.SGT_DEMO_TOKEN) return process.env.SGT_DEMO_TOKEN;
  if (process.env.SGT_FAKE_OIDC) {
    const r = await fetch(`${process.env.SGT_FAKE_OIDC}/token?sub=${MANAGER}&tenant=${TENANT}`);
    return (await r.json()).access_token;
  }
  const body = new URLSearchParams({
    grant_type: "password", client_id: process.env.SGT_DEMO_CLIENT ?? "sgt-dev", username: process.env.SGT_DEMO_USER ?? "mudur",
    password: process.env.SGT_DEMO_PASSWORD ?? "", scope: "openid",
  });
  const r = await fetch(`${AUTHORITY}/protocol/openid-connect/token`, { method: "POST", body });
  if (!r.ok) throw new Error(`Token alınamadı (${r.status}). SGT_DEMO_PASSWORD verin veya SGT_DEMO_TOKEN kullanın.`);
  return (await r.json()).access_token;
}

const token = await accessToken();
const get = async (path) => {
  const r = await fetch(`${API}/api/v1/${path}`, { headers: { authorization: `Bearer ${token}`, "x-terminal": "DEMO-01" } });
  if (!r.ok) throw new Error(`${path}: ${r.status}`);
  return r.json();
};

// Bağlı veri: casino kaynaklı konaklamanın oyuncusu (aynı kişi casino + slot + otelde).
const stays = (await get("hotel/reservations?status=CheckedIn&take=50")).items.filter((s) => s.playerId);
if (stays.length === 0) throw new Error("Casino kaynaklı konaklama yok: demo verisi eksik.");
const stay = stays[0];
const playerId = stay.playerId;
const checks = [];
const check = (name, ok, detail = "") => {
  checks.push({ name, ok, detail });
  process.stdout.write(`${ok ? "OK  " : "HATA"} ${name}${detail ? ` — ${detail}` : ""}` + "\n");
};

const browser = await chromium.launch();

async function session(theme) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1, locale: "tr-TR", timezoneId: "Asia/Famagusta" });
  await context.addInitScript(
    ({ theme, key, user }) => {
      window.localStorage.setItem("sgt.theme", theme);
      window.localStorage.setItem("sgt.locale", "tr");
      window.localStorage.setItem("sgt.terminal", "DEMO-01");
      window.sessionStorage.setItem(key, JSON.stringify(user));
    },
    {
      theme,
      key: `oidc.user:${AUTHORITY}:${CLIENT_ID}`,
      user: {
        id_token: "demo", access_token: token, token_type: "Bearer", scope: "openid profile",
        profile: { sub: MANAGER, name: "Demo Casino Müdürü" }, expires_at: Math.floor(Date.now() / 1000) + 80_000,
      },
    },
  );
  const page = await context.newPage();
  const errors = [];
  page.on("console", (m) => m.type() === "error" && errors.push(m.text()));
  page.on("pageerror", (e) => errors.push(String(e)));
  return { context, page, errors };
}

/** Menüden tıklayarak gider (istemci gezinmesi); sayfa yeniden yüklenirse işaret kaybolur. */
async function navigate(page, href) {
  const link = page.locator(`nav a[href="${href}"], aside a[href="${href}"]`).first();
  if ((await link.count()) === 0) throw new Error(`Menüde ${href} yok`);
  await link.click();
  await page.waitForURL(`**${href}`);
  await page.waitForLoadState("networkidle");
}

async function settle(page) {
  await page.waitForLoadState("networkidle");
  await page.waitForTimeout(400);
}

async function run(theme, shoot) {
  const { context, page, errors } = await session(theme);
  const snap = async (name) => shoot && (await page.screenshot({ path: join(OUT, `${name}-${theme}.png`), fullPage: false }));
  const text = async () => (await page.locator("main").innerText()).replace(/\s+/g, " ");

  // 1) Giriş: oturum açık, panel menüsü üç ürünü gösterir.
  await page.goto(`${BASE}/`);
  await settle(page);
  const navHrefs = await page.locator("nav a, aside a").evaluateAll((a) => a.map((x) => x.getAttribute("href")));
  const products = { casino: "/oyuncular", slot: "/slot/makineler", muhasebe: "/muhasebe/yevmiye" };
  for (const [name, href] of Object.entries(products)) check(`[${theme}] menüde ${name}`, navHrefs.includes(href), href);
  await page.evaluate(() => { window.__demoMarker = "ayni-sayfa"; });
  const sameDocument = async () => (await page.evaluate(() => window.__demoMarker)) === "ayni-sayfa";

  // 2) Oyuncu kartı (casino + loyalty + otel bağı)
  await navigate(page, "/oyuncular");
  await page.goto(`${BASE}/oyuncular/${playerId}`); // doğrudan bağlantı (kimlik veriden)
  await settle(page);
  const profile = await text();
  check(`[${theme}] oyuncu kartı açıldı`, /Kart|kart/.test(profile), profile.slice(0, 80));
  await page.evaluate(() => { window.__demoMarker = "ayni-sayfa"; });
  await snap("1-oyuncu-karti");

  // 3) Masa el sonucu (inspector) ve buy-in/çip izleme
  await navigate(page, "/canli-chip");
  check(`[${theme}] canlı çip ekranı`, (await text()).length > 40);
  await navigate(page, "/inspector");
  check(`[${theme}] inspector ekranı`, (await text()).length > 40);

  // 4) Ürün geçişi: S Slot
  await navigate(page, "/slot/makineler");
  await page.waitForTimeout(800);
  const slotText = await text();
  check(`[${theme}] slot makineleri ve son sayaç (SL-0001)`, /SL-0001/.test(slotText), slotText.slice(0, 60));
  await navigate(page, "/slot/performans");
  check(`[${theme}] slot performansı`, (await text()).length > 60);
  check(`[${theme}] S Plus→S Slot geçişinde tam sayfa yükleme yok`, await sameDocument());

  // 5) Comp (loyalty)
  await navigate(page, "/loyalty/comp");
  check(`[${theme}] comp ekranı`, (await text()).length > 40);

  // 6) S Vista: rezervasyon ve folio
  await page.getByRole("button", { name: "S Vista" }).or(page.getByRole("tab", { name: "S Vista" })).or(page.getByRole("link", { name: "S Vista" })).first().click();
  await page.waitForTimeout(600);
  const hotelHrefs = await page.locator("nav a, aside a").evaluateAll((a) => a.map((x) => x.getAttribute("href")));
  check(`[${theme}] S Vista menüsü`, hotelHrefs.includes("/otel/rezervasyonlar"), hotelHrefs.slice(0, 4).join(" "));
  await navigate(page, "/otel/rezervasyonlar");
  check(`[${theme}] S Slot→S Vista geçişinde tam sayfa yükleme yok`, await sameDocument());
  const detail = page.locator(`a[href*="${stay.id}"]`).first();
  if ((await detail.count()) > 0) {
    await detail.click();
    await settle(page);
  } else {
    await page.goto(`${BASE}/otel/rezervasyonlar/${stay.id}`);
    await settle(page);
    await page.evaluate(() => { window.__demoMarker = "ayni-sayfa"; });
  }
  const folio = await text();
  check(`[${theme}] folio: oda ücreti ve comp ödemesi`, /İkram|Comp/.test(folio) && /Oda ücreti/.test(folio) && /F&B/.test(folio), folio.slice(0, 80));
  await snap("2-otel-folio");

  // 7) Muhasebe
  await page.getByRole("button", { name: "S Plus" }).or(page.getByRole("tab", { name: "S Plus" })).or(page.getByRole("link", { name: "S Plus" })).first().click();
  await page.waitForTimeout(600);
  await navigate(page, "/muhasebe/yevmiye");
  await page.waitForTimeout(1000);
  const journal = await text();
  check(`[${theme}] yevmiye: elle + otomatik kayıt`, /kira/i.test(journal) && /hotel\.charge\.room/.test(journal) && /fb\.room_charge/.test(journal), journal.slice(0, 60));
  check(`[${theme}] S Vista→Muhasebe geçişinde tam sayfa yükleme yok`, await sameDocument());
  await snap("3-muhasebe-yevmiye");

  // 8) Günlük özet
  await navigate(page, "/raporlar/gunluk");
  // Bugün yalnız canlı veri vardır; tam simüle edilmiş son gün (dün) gösterilir: çip satışı, masa sonucu, slot, loyalty.
  const yesterday = new Date(Date.now() - 86_400_000).toLocaleDateString("sv", { timeZone: "Asia/Famagusta" });
  await page.locator('input[type="date"]').fill(yesterday);
  await page.getByRole("button", { name: "Yenile" }).click();
  await page.waitForTimeout(1500);
  const summary = await text();
  check(`[${theme}] günlük özet (${yesterday}): çip satışı, slot coin in, puan`, /TRY/.test(summary) && !/SLOT Para birimi Coin in Makine kazancı Kayıt yok/.test(summary) && /Kazanılan puan [1-9]/.test(summary), summary.slice(0, 120));
  check(`[${theme}] ürünler arası tüm gezinme tek sayfa içinde`, await sameDocument());
  await snap("4-gunluk-ozet");

  check(`[${theme}] konsol hatası yok`, errors.length === 0, errors.slice(0, 2).join(" | ").slice(0, 200));
  await context.close();
}

await run("dark", true);
await run("light", true);
await browser.close();
const failed = checks.filter((c) => !c.ok);
process.stdout.write(`\n${checks.length - failed.length}/${checks.length} kontrol geçti. Görüntüler: ${OUT}` + "\n");
process.exit(failed.length === 0 ? 0 : 1);
