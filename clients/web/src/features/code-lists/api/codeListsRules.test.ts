import { describe, expect, it } from "vitest";
import { normalizeCode, parseSortOrder } from "./codeListsRules";

describe("kod listeleri kuralları", () => {
  it("kod büyük harfe çevrilir ve biçimi denetlenir", () => {
    expect(normalizeCode(" cash_back_1 ")).toBe("CASH_BACK_1");
    expect(normalizeCode("kod-1")).toBeNull();
    expect(normalizeCode("")).toBeNull();
    expect(normalizeCode("A".repeat(41))).toBeNull();
  });

  it("sıra alanı yalnızca tam sayıdır", () => {
    expect(parseSortOrder("10")).toBe(10);
    expect(parseSortOrder("-1")).toBeNull();
    expect(parseSortOrder("1.5")).toBeNull();
  });
});
