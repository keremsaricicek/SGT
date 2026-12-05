import { describe, expect, it } from "vitest";
import { parsePositiveAmount, parseSignedAmount } from "./decimal";

describe("tutar girişi", () => {
  it("virgülü noktaya çevirir ve pozitif tutarı kabul eder", () => {
    expect(parsePositiveAmount(" 1250,50 ")).toBe("1250.50");
    expect(parsePositiveAmount("10")).toBe("10");
  });

  it("sıfır, negatif ve geçersiz girişi reddeder", () => {
    for (const bad of ["", "0", "-5", "abc", "1,2,3", "1e3"]) expect(parsePositiveAmount(bad)).toBeNull();
  });

  it("işaretli tutarda eksi ve artıyı kabul eder, sıfırı reddeder", () => {
    expect(parseSignedAmount("-300,5")).toBe("-300.5");
    expect(parseSignedAmount("+20")).toBe("20");
    expect(parseSignedAmount("0")).toBeNull();
    expect(parseSignedAmount("-")).toBeNull();
  });
});
