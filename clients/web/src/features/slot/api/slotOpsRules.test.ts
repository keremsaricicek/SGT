import { describe, expect, it } from "vitest";
import { isZeroAmount, parseCountedAmount, parseTaxPercent, validNote } from "./slotRules";

describe("S Slot ops kuralları", () => {
  it("vergi oranı 0–100 arası, en çok iki ondalık", () => {
    expect(parseTaxPercent("0")).toBe("0");
    expect(parseTaxPercent("12,5")).toBe("12.5");
    expect(parseTaxPercent("100")).toBe("100");
    expect(parseTaxPercent("100.01")).toBeNull();
    expect(parseTaxPercent("-1")).toBeNull();
    expect(parseTaxPercent("abc")).toBeNull();
  });

  it("sayılan tutar sıfır dahil, işaretsiz", () => {
    expect(parseCountedAmount("0")).toBe("0");
    expect(parseCountedAmount("1250.50")).toBe("1250.50");
    expect(parseCountedAmount("-5")).toBeNull();
  });

  it("fark sıfır kontrolü ondalık metni olarak yapılır", () => {
    expect(isZeroAmount("0")).toBe(true);
    expect(isZeroAmount("0.00")).toBe(true);
    expect(isZeroAmount("-0")).toBe(true);
    expect(isZeroAmount(null)).toBe(true);
    expect(isZeroAmount("0.01")).toBe(false);
    expect(isZeroAmount("-3")).toBe(false);
  });

  it("gerekçe metni boş olamaz ve sınırı aşamaz", () => {
    expect(validNote("   ")).toBeNull();
    expect(validNote(" ok ")).toBe("ok");
    expect(validNote("a".repeat(501))).toBeNull();
  });
});
