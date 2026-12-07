import { CODE_PATTERN } from "./codeListsService";

/** Kod biçimi: büyük harf, rakam, alt çizgi; en çok 40 karakter. Geçersizse null. */
export function normalizeCode(raw: string): string | null {
  const code = raw.trim().toUpperCase();
  return CODE_PATTERN.test(code) ? code : null;
}

/** Sıra alanı: 0..9999 tam sayı; geçersizse null. */
export function parseSortOrder(raw: string): number | null {
  const value = raw.trim();
  if (!/^\d{1,4}$/.test(value)) return null;
  return Number(value);
}
