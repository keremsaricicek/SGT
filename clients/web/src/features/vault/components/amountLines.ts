import { parsePositiveAmount } from "@/shared/format/decimal";
import type { DrawerAmount } from "../api/types";

export interface AmountLine {
  readonly instrument: string;
  readonly currency: string;
  readonly amount: string;
}

export function emptyLine(): AmountLine {
  return { instrument: "Cash", currency: "TRY", amount: "" };
}

/** Satırları API biçimine çevirir; boş liste ya da geçersiz tutar varsa null. Hesap yapılmaz. */
export function toDrawerAmounts(lines: readonly AmountLine[]): DrawerAmount[] | null {
  if (lines.length === 0) return null;
  const result: DrawerAmount[] = [];
  for (const line of lines) {
    const amount = parsePositiveAmount(line.amount);
    if (!amount) return null;
    result.push({ instrument: line.instrument as DrawerAmount["instrument"], currency: line.currency, amount });
  }
  return result;
}
