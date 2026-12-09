/** Sıfır dahil negatif olmayan tutar (depozito, ek ücret için): Türkçe ondalık virgülü kabul edilir; geçersizse null. */
export function parseNonNegativeAmount(value: string): string | null {
  const normalized = value.trim().replace(",", ".");
  return /^\d+(\.\d+)?$/.test(normalized) ? normalized : null;
}
