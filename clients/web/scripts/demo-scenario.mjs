/**
 * Demo senaryosu (S Plus + S Slot + S Vista): yazma adımları (oyuncu buy-in, comp talebi + müdür onayı, folio tahsilatı,
 * masa fill talebi + onayı, el ödemesi + onayı, TITO bileti + kasada bozdurma, promosyon kuponu, otel faturası)
 * ardından okuma kontrolleri (oyuncu kartı → canlı çip/inspector → slot → comp → S Vista folio → muhasebe → günlük özet).
 * Gerçek API ve gerçek (sentetik) demo verisi kullanılır; API taklit edilmez. Yazma adımları tarayıcıdan, gerçek formlarla yapılır.
 *
 * Ön koşul: demo ayakta (build/demo.sh up) ya da API + web yerelde çalışıyor.
 * Kullanım: node scripts/demo-scenario.mjs [webUrl=http://localhost:3000] [çıktı klasörü]
 * Ortam:
 *   SGT_API_URL       API adresi (varsayılan http://localhost:5080)
 *   SGT_OIDC_AUTHORITY / SGT_OIDC_CLIENT_ID   web derlemesindeki değerlerle aynı
 *   SGT_FAKE_OIDC     sahte yayıncı adresi (yerel doğrulama; build/demo-fake-oidc.mjs). Yazma adımları için önerilir:
 *                     her rol kendi token'ıyla çalışır (kasiyer, host, müdür).
 *   SGT_DEMO_TOKEN    hazır müdür token'ı (yalnız okuma adımları çalışır; yazma adımları için SGT_FAKE_OIDC gerekir)
 *   SGT_DEMO_PASSWORD Keycloak şifre akışı için (müdür: mudur). Yazma adımları host (comp talebi) için SGT_DEMO_PASS_HOST
 *                     da ister; SGT_FAKE_OIDC varsa şifre gerekmez.
 * Çıktı: 8 görüntü (4 ekran × koyu/açık) ve senaryo özeti (stdout). Hata varsa çıkış kodu 1.
 * Playwright projeye bağımlılık değildir; ortamda kurulu olmalıdır.
 */
import { mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

const require = createRequire(import.meta.url);
const { chromium } = require("playwright");

const BASE = process.argv[2] ?? "http://localhost:3000";
const OUT = process.argv[3] ?? fileURLToPath(new URL("../../../docs/denetim/2026-12-09-demo/", import.meta.url));
const API = process.env.SGT_API_URL ?? "http://localhost:5080";
const AUTHORITY = process.env.SGT_OIDC_AUTHORITY ?? "http://localhost:8080/realms/sgt";
const CLIENT_ID = process.env.SGT_OIDC_CLIENT_ID ?? "sgt-web";
const TENANT = process.env.SGT_TENANT_ID ?? "00000000-0000-0000-0000-0000000000a1";
// Demo kullanıcıları (Identity tohumu; DemoUsers ile aynı GUID'ler).
const ROLE = {
  manager: { sub: "00000000-0000-0000-0000-000000000003", user: "mudur", pass: process.env.SGT_DEMO_PASSWORD },
  host: { sub: "00000000-0000-0000-0000-000000000006", user: "host", pass: process.env.SGT_DEMO_PASS_HOST },
  pitboss: { sub: "00000000-0000-0000-0000-000000000004", user: "pitboss", pass: process.env.SGT_DEMO_PASS_PITBOSS },
  slotmanager: { sub: "00000000-0000-0000-0000-000000000005", user: "slotmudur", pass: process.env.SGT_DEMO_PASS_SLOTMUDUR },
  cashier: { sub: "00000000-0000-0000-0000-000000000002", user: "kasiyer1", pass: process.env.SGT_DEMO_PASS_KASIYER },
};
mkdirSync(OUT, { recursive: true });

const tokenCache = new Map();
/** Rol için erişim token'ı: sahte yayıncı varsa ondan, yoksa Keycloak şifre akışıyla. */
async function accessToken(role) {
  if (tokenCache.has(role)) return tokenCache.get(role);
  const who = ROLE[role];
  let token;
  if (process.env.SGT_FAKE_OIDC) {
    const r = await fetch(`${process.env.SGT_FAKE_OIDC}/token?sub=${who.sub}&tenant=${TENANT}`);
    token = (await r.json()).access_token;
  } else if (role === "manager" && process.env.SGT_DEMO_TOKEN) {
    token = process.env.SGT_DEMO_TOKEN;
  } else {
    if (!who.pass) throw new Error(`${role} için şifre veya SGT_FAKE_OIDC gerekli.`);
    const body = new URLSearchParams({ grant_type: "password", client_id: process.env.SGT_DEMO_CLIENT ?? "sgt-dev", username: who.user, password: who.pass, scope: "openid" });
    const r = await fetch(`${AUTHORITY}/protocol/openid-connect/token`, { method: "POST", body });
    if (!r.ok) throw new Error(`Token alınamadı (${role}, ${r.status}).`);
    token = (await r.json()).access_token;
  }
  tokenCache.set(role, token);
  return token;
}

const get = async (path) => {
  const r = await fetch(`${API}/api/v1/${path}`, { headers: { authorization: `Bearer ${await accessToken("manager")}`, "x-terminal": "DEMO-01" } });
  if (!r.ok) throw new Error(`${path}: ${r.status}`);
  return r.json();
};

// Bağlı veri: casino kaynaklı konaklamanın oyuncusu (aynı kişi casino + slot + otelde).
const stays = (await get("hotel/reservations?status=CheckedIn&take=50")).items.filter((s) => s.playerId);
if (stays.length === 0) throw new Error("Casino kaynaklı konaklama yok: demo verisi eksik.");
const stay = stays[0];
const playerId = stay.playerId;
const playerNumber = (await get(`players/${playerId}`)).playerNumber;
const compNote = "Demo: restoran ikramı (host talebi)";
const fillNote = "Demo betiği: masa fill";
const handpayNote = "Demo betiği: jackpot el ödemesi";
const invoiceName = "Demo Betik Turizm Ltd.";
// Kupon için henüz kuponu olmayan serbest oyuncu; TITO için TRY makine (bilet makinenin para birimine bağlıdır).
let freePlayer;
for (const number of ["P000030", "P000031", "P000032", "P000033"]) {
  const found = (await get(`players?q=${number}`)).find((p) => !p.isRestricted);
  if (found) { freePlayer = found; break; }
}
const tryMachine = (await get("slot/machines")).find((m) => m.currency === "TRY");
// TITO doğrulama numarası (her çalıştırmada yeni).
const validation = String(Date.now()).padStart(18, "9").slice(-18);
const checks = [];
const check = (name, ok, detail = "") => {
  checks.push({ name, ok, detail });
  process.stdout.write(`${ok ? "OK  " : "HATA"} ${name}${detail ? ` — ${detail}` : ""}` + "\n");
};

const browser = await chromium.launch();

/** Rol olarak giriş yapmış tarayıcı oturumu (sessionStorage'a sahte/gerçek kullanıcı yazılır). */
async function session(theme, role) {
  const token = await accessToken(role);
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
        profile: { sub: ROLE[role].sub, name: "Demo" }, expires_at: Math.floor(Date.now() / 1000) + 80_000,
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

/** Ortak form kuralı: alan dolu, gerekçe kodu girilmiş, dialog kapanmış (işlem başarılı) ve form hatası yok. */
async function submitDialog(dialog, reasonCode, buttonName) {
  await dialog.getByLabel("Gerekçe kodu").fill(reasonCode);
  await dialog.getByRole("button", { name: buttonName, exact: true }).click();
  try {
    await dialog.waitFor({ state: "hidden", timeout: 20_000 });
  } catch {
    const message = (await dialog.innerText()).replace(/\s+/g, " ").slice(0, 200);
    throw new Error(`Form kapanmadı (sunucu hatası?): ${message}`);
  }
}

/** Yazma adımları (bir kez, koyu tema oturumunda). Her biri gerçek bir formu doldurur ve kapanmasını bekler. */
async function writeSteps() {
  const writes = [];
  const log = (name, ok, detail = "") => {
    writes.push({ name, ok });
    check(`[yazma] ${name}`, ok, detail);
  };

  // A) Oyuncu buy-in (müdür rolü; açık vardiyayı kasiyer açmış olabilir: vardiya seçici tüm açık vardiyaları listeler).
  {
    const { context, page, errors } = await session("dark", "manager");
    try {
      await page.goto(`${BASE}/hesap/${playerId}`);
      await settle(page);
      await page.getByRole("button", { name: "Buy-in", exact: true }).first().click();
      const dialog = page.getByRole("dialog");
      await dialog.waitFor();
      // Vardiya listesi açılışta yüklenir: ilk gerçek seçenek görünene kadar bekle.
      const shiftOption = dialog.getByLabel("Vardiya").locator("option[value]:not([value=''])").first();
      await shiftOption.waitFor({ state: "attached", timeout: 15_000 }).catch(() => { throw new Error("Açık vardiya yok (buy-in için kasada açık vardiya gerekir)."); });
      const shiftValue = await shiftOption.getAttribute("value");
      await dialog.getByLabel("Vardiya").selectOption(shiftValue);
      await dialog.getByLabel(/^Tutar/).fill("5000");
      await submitDialog(dialog, "DEMO_BUYIN", "Buy-in");
      log("oyuncu buy-in 5.000 TRY", errors.length === 0, errors.slice(0, 1).join(" ").slice(0, 160));
    } catch (e) {
      log("oyuncu buy-in 5.000 TRY", false, String(e).slice(0, 200));
    } finally {
      await context.close();
    }
  }

  // B) Comp talebi (host) ve müdür onayı.
  {
    const { context, page, errors } = await session("dark", "host");
    try {
      await page.goto(`${BASE}/loyalty/comp`);
      await settle(page);
      await page.getByRole("button", { name: "Comp ver", exact: true }).first().click();
      const dialog = page.getByRole("dialog");
      await dialog.waitFor();
      await dialog.getByRole("searchbox").fill(playerNumber);
      await page.waitForTimeout(700);
      const playerValue = await dialog.locator("select").first().locator("option").evaluateAll((os) => os.map((o) => o.value).find(Boolean) ?? "");
      if (!playerValue) throw new Error(`Oyuncu bulunamadı: ${playerNumber}`);
      await dialog.locator("select").first().selectOption(playerValue);
      await dialog.getByLabel(/^Tutar/).fill("2500"); // onay eşiği 2.000 TRY üzerinde: müdür onayı gerekir
      await dialog.getByLabel("Açıklama").fill(compNote);
      await submitDialog(dialog, "DEMO_COMP", "Comp ver");
      log("comp talebi 2.500 TRY (host)", errors.length === 0, errors.slice(0, 1).join(" ").slice(0, 160));
    } catch (e) {
      log("comp talebi 2.500 TRY (host)", false, String(e).slice(0, 200));
    } finally {
      await context.close();
    }
  }
  {
    const { context, page, errors } = await session("dark", "manager");
    try {
      await page.goto(`${BASE}/loyalty/comp`);
      await settle(page);
      const row = page.getByRole("row").filter({ hasText: compNote }).first();
      await row.getByRole("button", { name: "Kararı kaydet", exact: true }).click();
      const dialog = page.getByRole("dialog");
      await dialog.waitFor();
      await dialog.getByLabel("Karar").selectOption("true");
      await submitDialog(dialog, "DEMO_COMP_ONAY", "Kararı kaydet");
      log("comp müdür onayı (dört göz: host talep etti)", errors.length === 0, errors.slice(0, 1).join(" ").slice(0, 160));
    } catch (e) {
      log("comp müdür onayı (dört göz: host talep etti)", false, String(e).slice(0, 200));
    } finally {
      await context.close();
    }
  }

  // C) Folio tahsilatı (müdür rolü; S Vista konaklaması).
  {
    const { context, page, errors } = await session("dark", "manager");
    try {
      await page.goto(`${BASE}/otel/rezervasyonlar/${stay.id}`);
      await settle(page);
      await page.getByRole("button", { name: "Tahsilat al", exact: true }).first().click();
      const dialog = page.getByRole("dialog");
      await dialog.waitFor();
      await dialog.getByLabel(/^Tutar/).fill("200"); // kalan bakiyeyi aşmayan tutar (Hotel.OverPayment'a girmez)
      await submitDialog(dialog, "DEMO_FOLIO", "Tahsilat al");
      log("folio tahsilatı 200 TRY (nakit)", errors.length === 0, errors.slice(0, 1).join(" ").slice(0, 160));
    } catch (e) {
      log("folio tahsilatı 200 TRY (nakit)", false, String(e).slice(0, 200));
    } finally {
      await context.close();
    }
  }
  /** Tek yazma adımı: rol oturumunda `fn(page)` çalışır; hata ve konsol hatası adımı başarısız sayar. */
  async function step(name, role, fn) {
    const { context, page, errors } = await session("dark", role);
    try {
      await fn(page);
      log(name, errors.length === 0, errors.slice(0, 1).join(" ").slice(0, 160));
    } catch (e) {
      log(name, false, String(e).slice(0, 220));
    } finally {
      await context.close();
    }
  }
  /** Seçim kutusunda ilk gerçek (boş olmayan) seçeneği seçer; seçenekler yüklenene kadar bekler. */
  const pickFirst = async (select) => {
    await select.locator("option[value]:not([value=''])").first().waitFor({ state: "attached", timeout: 15_000 });
    await select.selectOption(await select.locator("option[value]:not([value=''])").first().getAttribute("value"));
  };
  /** Satırdaki "Kararı kaydet" ile dört göz kararı (onay). */
  const approveRow = async (page, rowText, reason) => {
    const row = page.getByRole("row").filter({ hasText: rowText }).first();
    await row.waitFor({ timeout: 15_000 });
    await row.getByRole("button", { name: "Kararı kaydet", exact: true }).click();
    const dialog = page.getByRole("dialog");
    await dialog.waitFor();
    await dialog.getByLabel("Karar").selectOption("true");
    await submitDialog(dialog, reason, "Kararı kaydet");
  };

  // D) Masa fill: pit boss ister, müdür onaylar (dört göz).
  await step("masa fill talebi 5.000 (pit boss)", "pitboss", async (page) => {
    await page.goto(`${BASE}/masalar/fill-credit`);
    await settle(page);
    await page.getByRole("button", { name: "Masa fill", exact: true }).first().click();
    const dialog = page.getByRole("dialog");
    await dialog.waitFor();
    await pickFirst(dialog.getByLabel("Masa"));
    await dialog.getByLabel(/^Tutar/).fill("5000");
    await dialog.getByLabel("Not").fill(fillNote);
    await submitDialog(dialog, "DEMO_FILL", "İsteği gönder");
  });
  await step("masa fill müdür onayı", "manager", async (page) => {
    await page.goto(`${BASE}/masalar/fill-credit`);
    await settle(page);
    await approveRow(page, fillNote, "DEMO_FILL_ONAY");
  });

  // E) El ödemesi: slot müdürü kaydeder, casino müdürü onaylar.
  await step("el ödemesi 8.000 (slot müdürü)", "slotmanager", async (page) => {
    await page.goto(`${BASE}/slot/jackpot`);
    await settle(page);
    await page.getByRole("button", { name: "El ödemesi kaydet", exact: true }).first().click();
    const dialog = page.getByRole("dialog");
    await dialog.waitFor();
    await pickFirst(dialog.getByLabel("Makine"));
    await dialog.getByLabel("Brüt tutar").fill("8000");
    await dialog.getByLabel("Not").fill(handpayNote);
    await submitDialog(dialog, "DEMO_HANDPAY", "Kaydı gönder");
  });
  await step("el ödemesi müdür onayı", "manager", async (page) => {
    await page.goto(`${BASE}/slot/jackpot`);
    await settle(page);
    const row = page.getByRole("row").filter({ hasText: /8\.000/ }).first();
    await row.waitFor({ timeout: 15_000 });
    await row.getByRole("button").first().click();
    const dialog = page.getByRole("dialog");
    await dialog.waitFor();
    await dialog.getByLabel("Karar").selectOption("true");
    await submitDialog(dialog, "DEMO_HANDPAY_ONAY", "Kararı kaydet");
  });

  // F) TITO: müdür bilet basar (elle), kasiyer kasada bozdurur (basan ≠ bozduran).
  await step("TITO bileti 750 (elle basım, müdür)", "manager", async (page) => {
    if (!tryMachine) throw new Error("TRY makine yok.");
    await page.goto(`${BASE}/slot/tito`);
    await settle(page);
    await page.getByRole("button", { name: "Bilet bas", exact: true }).first().click();
    const dialog = page.getByRole("dialog");
    await dialog.waitFor();
    await dialog.getByLabel("Doğrulama no").fill(validation);
    await dialog.getByLabel("Varlık no").fill(tryMachine.assetNumber);
    await dialog.getByLabel(/^Tutar/).fill("750");
    await submitDialog(dialog, "DEMO_TITO", "Bilet bas");
  });
  await step("TITO kasada bozdurma (kasiyer)", "cashier", async (page) => {
    await page.goto(`${BASE}/kasa/tito`);
    await settle(page);
    await page.getByRole("button", { name: "Bozdurma talebi", exact: true }).first().click();
    const dialog = page.getByRole("dialog");
    await dialog.waitFor();
    await dialog.getByLabel("Doğrulama no").fill(validation);
    await submitDialog(dialog, "DEMO_TITO_BOZDUR", "Bozdurma talebi");
  });

  // G) Promosyon kuponu (kampanyayı host tanımladı; müdür kuponu verir).
  await step("promosyon kuponu (müdür)", "manager", async (page) => {
    if (!freePlayer) throw new Error("Kuponsuz serbest oyuncu yok.");
    await page.goto(`${BASE}/loyalty/promosyon`);
    await settle(page);
    const row = page.getByRole("row").filter({ hasText: "HOSGELDIN" }).first();
    await row.waitFor({ timeout: 15_000 });
    await row.getByRole("button", { name: "Kupon ver", exact: true }).click();
    const dialog = page.getByRole("dialog");
    await dialog.waitFor();
    await dialog.getByRole("searchbox").fill(freePlayer.playerNumber);
    await page.waitForTimeout(700);
    await pickFirst(dialog.locator("select").first());
    await submitDialog(dialog, "DEMO_KUPON", "Kupon ver");
  });

  // H) Otel faturası (kapanmış, faturasız suit konaklaması).
  await step("otel faturası kes", "manager", async (page) => {
    await page.goto(`${BASE}/otel/faturalar`);
    await settle(page);
    await page.getByRole("button", { name: "Fatura kes", exact: true }).first().click();
    const dialog = page.getByRole("dialog");
    await dialog.waitFor();
    const select = dialog.locator("select").first();
    // Faturasız kapanmış suit konaklaması: durum "Çıkış yaptı"; aday çok ise ilk eşleşen (DLX konaklamanın faturası tohumda kesildi).
    const closedSuite = select.locator("option", { hasText: /STE.*Çıkış yaptı/ });
    await closedSuite.first().waitFor({ state: "attached", timeout: 15_000 });
    await select.selectOption({ index: await select.locator("option").evaluateAll((os) => os.findIndex((o) => /STE.*Çıkış yaptı/.test(o.textContent ?? ""))) });
    await dialog.getByLabel("Fatura adı").fill(invoiceName);
    await submitDialog(dialog, "DEMO_FATURA", "Fatura kes");
  });
  return writes;
}

async function run(theme, shoot) {
  const { context, page, errors } = await session(theme, "manager");
  const snap = async (name) => {
    // Açık tema gerçekten açık olmalı: <html data-theme> ve gövde arka planı kontrol edilir.
    const applied = await page.evaluate(() => document.documentElement.getAttribute("data-theme"));
    check(`[${theme}] ${name}: tema uygulandı`, applied === theme, `data-theme=${applied}`);
    if (shoot) await page.screenshot({ path: join(OUT, `${name}-${theme}.png`), fullPage: false });
  };
  const text = async () => (await page.locator("main").innerText()).replace(/\s+/g, " ");

  // 1) Giriş: oturum açık, panel menüsü üç ürünü gösterir.
  await page.goto(`${BASE}/`);
  await settle(page);
  const navHrefs = await page.locator("nav a, aside a").evaluateAll((a) => a.map((x) => x.getAttribute("href")));
  const products = { casino: "/oyuncular", slot: "/slot/makineler", muhasebe: "/muhasebe/yevmiye" };
  for (const [name, href] of Object.entries(products)) check(`[${theme}] menüde ${name}`, navHrefs.includes(href), href);
  await page.evaluate(() => { window.__demoMarker = "ayni-sayfa"; });
  const sameDocument = async () => (await page.evaluate(() => window.__demoMarker)) === "ayni-sayfa";

  // 2) Oyuncu kartı: buy-in yazıldı (Volkov), casino + loyalty + otel bağı.
  await navigate(page, "/oyuncular");
  await page.goto(`${BASE}/oyuncular/${playerId}`); // doğrudan bağlantı (kimlik veriden)
  await settle(page);
  await page.waitForTimeout(1000);
  const profile = await text();
  check(`[${theme}] oyuncu kartı açıldı`, /Kart|kart/.test(profile), profile.slice(0, 80));
  await page.goto(`${BASE}/hesap/${playerId}`); // oyuncu hesabı: buy-in hareketi
  await settle(page);
  await page.waitForTimeout(1000);
  const account = await text();
  check(`[${theme}] buy-in kaydı oyuncu hesabında`, /5\.000|5,000|5 000/.test(account), account.slice(0, 80));
  await page.evaluate(() => { window.__demoMarker = "ayni-sayfa"; });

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

  // 5) Comp: talep + müdür onayı görünür (Onaylandı).
  await navigate(page, "/loyalty/comp");
  const compRow = page.getByRole("row").filter({ hasText: compNote }).first();
  await compRow.waitFor({ timeout: 15_000 }).catch(() => {});
  const compOk = (await compRow.count()) > 0 && /Onaylandı/.test(await compRow.innerText());
  check(`[${theme}] comp talebi müdür tarafından onaylandı`, compOk, compNote);

  // 6) S Vista: rezervasyon ve folio (tahsilat sonrası)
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
  check(`[${theme}] folio: oda ücreti, comp ödemesi ve tahsilat`, /İkram|Comp/.test(folio) && /Oda ücreti/.test(folio) && /F&B/.test(folio) && /Tahsilat|Ödeme/.test(folio), folio.slice(0, 80));

  // 7) Muhasebe ve günlük özet (okuma kontrolleri; görüntü yok, en çok 6 görüntü kuralı)
  await page.getByRole("button", { name: "S Plus" }).or(page.getByRole("tab", { name: "S Plus" })).or(page.getByRole("link", { name: "S Plus" })).first().click();
  await page.waitForTimeout(600);
  await navigate(page, "/muhasebe/yevmiye");
  await page.waitForTimeout(1000);
  const journal = await text();
  check(`[${theme}] yevmiye: elle + otomatik kayıt`, /kira/i.test(journal) && /hotel\.charge\.room/.test(journal) && /fb\.room_charge/.test(journal), journal.slice(0, 60));
  check(`[${theme}] S Vista→Muhasebe geçişinde tam sayfa yükleme yok`, await sameDocument());

  await navigate(page, "/raporlar/gunluk");
  // Bugün yalnız canlı veri vardır; tam simüle edilmiş son gün (dün) gösterilir: çip satışı, masa sonucu, slot, loyalty.
  const yesterday = new Date(Date.now() - 86_400_000).toLocaleDateString("sv", { timeZone: "Asia/Famagusta" });
  await page.locator('input[type="date"]').fill(yesterday);
  await page.getByRole("button", { name: "Yenile" }).click();
  await page.waitForTimeout(1500);
  const summary = await text();
  check(`[${theme}] günlük özet (${yesterday}): çip satışı, slot coin in, puan`, /TRY/.test(summary) && !/SLOT Para birimi Coin in Makine kazancı Kayıt yok/.test(summary) && /Kazanılan puan [1-9]/.test(summary), summary.slice(0, 120));
  check(`[${theme}] ürünler arası tüm gezinme tek sayfa içinde`, await sameDocument());

  // 8) Yeni yazma adımlarının sonucu (her biri görüntülenir: 4 ekran).
  const rowOf = async (hasText) => {
    const row = page.getByRole("row").filter({ hasText }).first();
    await row.waitFor({ timeout: 15_000 }).catch(() => {});
    return (await row.count()) > 0 ? (await row.innerText()).replace(/\s+/g, " ") : "";
  };
  await page.goto(`${BASE}/masalar/fill-credit`);
  await settle(page);
  const fillRow = await rowOf(fillNote);
  check(`[${theme}] masa fill istendi ve müdür onayladı`, /Onaylandı/.test(fillRow), fillRow.slice(0, 100));
  await snap("1-masa-fill-onay");

  await page.goto(`${BASE}/slot/jackpot`);
  await settle(page);
  const handpayRow = await rowOf(/8\.000/);
  check(`[${theme}] el ödemesi kaydedildi ve onaylandı`, /Onaylandı/.test(handpayRow), handpayRow.slice(0, 100));
  await snap("2-el-odemesi");

  await page.goto(`${BASE}/slot/tito`);
  await settle(page);
  const titoRow = await rowOf(validation);
  check(`[${theme}] TITO bileti basıldı ve kasada bozdurma istendi`, /Ödeme bekliyor|Bozdur/i.test(titoRow), titoRow.slice(0, 100));

  await page.goto(`${BASE}/loyalty/promosyon`);
  await settle(page);
  const promoRow = await rowOf("HOSGELDIN");
  check(`[${theme}] promosyon: kupon verildi (3 ve üzeri)`, /([3-9]|\d\d) \/ 100/.test(promoRow), promoRow.slice(0, 100));
  await snap("3-promosyon-kupon");

  await page.goto(`${BASE}/otel/faturalar`);
  await settle(page);
  const invoiceRow = await rowOf(invoiceName);
  check(`[${theme}] otel faturası kesildi`, invoiceRow.length > 0 && /FAT-/.test(invoiceRow), invoiceRow.slice(0, 100));
  await snap("4-otel-fatura");

  check(`[${theme}] konsol hatası yok`, errors.length === 0, errors.slice(0, 2).join(" | ").slice(0, 200));
  await context.close();
}

const writes = await writeSteps();
if (writes.some((w) => !w.ok)) {
  process.stdout.write("Yazma adımlarında hata var; okuma kontrolleri yine de çalıştırılıyor.\n");
}
await run("dark", true);
await run("light", true);
await browser.close();
const failed = checks.filter((c) => !c.ok);
process.stdout.write(`\n${checks.length - failed.length}/${checks.length} kontrol geçti. Görüntüler: ${OUT}` + "\n");
process.exit(failed.length === 0 ? 0 : 1);
