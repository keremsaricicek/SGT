import { describe, expect, it } from "vitest";
import { dayRangeIso, localInputToIso, parseValidityDays, todayDate } from "./titoRules";

describe("TITO yardımcıları", () => {
  it("geçerlilik günü: boş varsayılandır, aralık dışı ve metin geçersizdir", () => {
    expect(parseValidityDays("")).toBeNull();
    expect(parseValidityDays(" 30 ")).toBe(30);
    expect(parseValidityDays("0")).toBeUndefined();
    expect(parseValidityDays("3651")).toBeUndefined();
    expect(parseValidityDays("1,5")).toBeUndefined();
  });

  it("gün aralığı başlangıç ≤ bitiş olmalı", () => {
    expect(dayRangeIso("2026-12-07", "2026-12-06")).toBeNull();
    const range = dayRangeIso("2026-12-06", "2026-12-07");
    expect(range && new Date(range.from).getTime() < new Date(range.to).getTime()).toBe(true);
  });

  it("yerel zaman girişi ISO'ya çevrilir, geçersiz metin null döner", () => {
    expect(localInputToIso("not-a-date")).toBeNull();
    expect(localInputToIso("2026-12-07T10:30")).toMatch(/Z$/);
    expect(todayDate(new Date(2026, 11, 7))).toBe("2026-12-07");
  });
});
