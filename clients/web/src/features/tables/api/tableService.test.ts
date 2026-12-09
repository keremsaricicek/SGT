import { describe, expect, it } from "vitest";
import { parseNonNegative, parseOptionalNonNegative } from "./tableService";

describe("masa tutar ayrıştırma", () => {
  it("sıfır ve ondalıklı tutarı kabul eder, virgülü noktaya çevirir", () => {
    expect(parseNonNegative("0")).toBe("0");
    expect(parseNonNegative(" 12,50 ")).toBe("12.50");
    expect(parseNonNegative("-1")).toBeNull();
    expect(parseNonNegative("abc")).toBeNull();
  });
  it("boş kapanış stokunu null, geçersizi undefined döner", () => {
    expect(parseOptionalNonNegative("")).toBeNull();
    expect(parseOptionalNonNegative("5")).toBe("5");
    expect(parseOptionalNonNegative("x")).toBeUndefined();
  });
});
