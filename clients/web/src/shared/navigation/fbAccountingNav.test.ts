import { describe, expect, it } from "vitest";
import { NAV_ENTRIES, NAV_GROUPS, visibleNav } from "./routes";

describe("F&B ve muhasebe menüsü", () => {
  it("her ekran kodu ve adres tektir; gruplar tanımlıdır", () => {
    expect(new Set(NAV_ENTRIES.map((e) => e.screen)).size).toBe(NAV_ENTRIES.length);
    expect(new Set(NAV_ENTRIES.map((e) => e.href)).size).toBe(NAV_ENTRIES.length);
    for (const entry of NAV_ENTRIES) expect(NAV_GROUPS).toContain(entry.group);
  });

  it("yalnızca yetkili ekranlar listelenir", () => {
    const allowed = new Set(["fb.tabs", "accounting.trial_balance", "cage.fb_cash"]);
    const nav = visibleNav((s) => allowed.has(s)).map((e) => e.href);
    expect(nav).toEqual(["/kasa/fb-nakit", "/fb/adisyon", "/muhasebe/mizan"]);
  });
});
