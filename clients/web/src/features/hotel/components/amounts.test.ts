import { describe, expect, it } from "vitest";
import { parseNonNegativeAmount } from "./amounts";

describe("negatif olmayan tutar", () => {
  it("sıfırı ve virgüllü değeri kabul eder, eksiyi ve metni reddeder", () => {
    expect(parseNonNegativeAmount("0")).toBe("0");
    expect(parseNonNegativeAmount("1250,5")).toBe("1250.5");
    expect(parseNonNegativeAmount("12,5")).toBe("12.5");
    expect(parseNonNegativeAmount("-1")).toBeNull();
    expect(parseNonNegativeAmount("abc")).toBeNull();
  });
});
