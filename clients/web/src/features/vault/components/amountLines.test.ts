import { describe, expect, it } from "vitest";
import { emptyLine, toDrawerAmounts } from "./amountLines";

describe("tutar satırları", () => {
  it("geçerli satırları sözleşme biçimine çevirir", () => {
    expect(toDrawerAmounts([{ instrument: "Chips", currency: "EUR", amount: "250" }])).toEqual([{ instrument: "Chips", currency: "EUR", amount: "250" }]);
    // binlik ayırıcı desteklenmez
    expect(toDrawerAmounts([{ ...emptyLine(), amount: "1.000,5" }])).toBeNull();
  });

  it("boş liste ve geçersiz tutarı reddeder", () => {
    expect(toDrawerAmounts([])).toBeNull();
    expect(toDrawerAmounts([{ ...emptyLine(), amount: "0" }])).toBeNull();
  });

  it("virgüllü ondalığı noktaya çevirir", () => {
    expect(toDrawerAmounts([{ ...emptyLine(), amount: "100,25" }])).toEqual([{ instrument: "Cash", currency: "TRY", amount: "100.25" }]);
  });
});
