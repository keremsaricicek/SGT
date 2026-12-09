import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createOfficialSettingsService, parseTaxPercent, parseThreshold } from "./officialSettingsService";

describe("eşik ve yüzde doğrulama", () => {
  it("boş eşik 'yok' demektir; geçersiz tutar reddedilir", () => {
    expect(parseThreshold("  ")).toBeNull();
    expect(parseThreshold("5000,50")).toBe("5000.50");
    expect(parseThreshold("0")).toBeUndefined();
    expect(parseThreshold("1.234")).toBeUndefined();
  });

  it("vergi oranı 0–100 arası, en çok iki ondalıklı", () => {
    expect(parseTaxPercent("")).toBeNull();
    expect(parseTaxPercent("18")).toBe("18");
    expect(parseTaxPercent("100.5")).toBeNull();
    expect(parseTaxPercent("12.345")).toBeNull();
  });
});

describe("OfficialSettingsService", () => {
  it("öneriyi tüm para birimleriyle ve null eşiklerle gönderir", async () => {
    const fake = fakeFetch([{ method: "POST", path: "/api/v1/reports/official-settings/proposals" }]);
    const requestId = "44444444-4444-4444-8444-444444444444";
    await createOfficialSettingsService(testApi(fake.fetch)).propose({
      requestId,
      enabled: true,
      thresholds: { TRY: "5000", EUR: null, GBP: null, USD: null },
      taxPercent: "18",
      taxNumber: null,
      reasonCode: "RESMI_AYAR",
    });
    expect(fake.requests[0]?.body).toMatchObject({ requestId, enabled: true, thresholds: { TRY: "5000", EUR: null } });
  });
});
