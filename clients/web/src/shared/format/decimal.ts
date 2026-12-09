/** Ortak para/işlem sabitleri (Spec 013 dili; sunucu sözleşmesiyle aynı değerler). */
export const CURRENCIES = ["TRY", "EUR", "GBP", "USD"] as const;
export const INSTRUMENTS = ["Cash", "Chips", "Plaque"] as const;
export type InstrumentName = (typeof INSTRUMENTS)[number];

/** Pozitif tutar: Türkçe ondalık virgülü noktaya çevrilir; sıfır, eksi ve bilimsel gösterim geçersizdir. */
export function parsePositiveAmount(value: string): string | null {
  const normalized = value.trim().replace(",", ".");
  return /^\d+(\.\d+)?$/.test(normalized) && Number(normalized) > 0 ? normalized : null;
}

/** İşaretli tutar (chip değişimi gibi): + ya da − kabul edilir, sıfır geçersizdir. Hesap yapılmaz, yalnızca doğrulanır. */
export function parseSignedAmount(value: string): string | null {
  const normalized = value.trim().replace(",", ".");
  if (!/^[+-]?\d+(\.\d+)?$/.test(normalized)) return null;
  if (Number(normalized) === 0) return null;
  return normalized.startsWith("+") ? normalized.slice(1) : normalized;
}

/** Her istek (komut) için istemci kaynaklı idempotency anahtarı. */
export function newRequestId(): string {
  return crypto.randomUUID();
}
