/**
 * S Slot istemci kuralları (saf fonksiyonlar, test edilebilir). Sunucu aynı kuralları yeniden denetler;
 * burada yalnızca form ve CSV önizlemesi için erken geri bildirim verilir. Tutarlar metin olarak taşınır, hesap yapılmaz.
 */

export const CSV_MAX_ROWS = 5000;
export const CSV_REQUIRED_COLUMNS = ["asset_number", "read_at", "coin_in", "coin_out", "jackpot", "games_played"] as const;

const DECIMAL_2 = /^\d+(\.\d{1,2})?$/;
const INTEGER = /^\d+$/;
const SIGNED_DECIMAL_2 = /^-?\d+(\.\d{1,2})?$/;
const SIGNED_INTEGER = /^-?\d+$/;

/** Sayaç ve tutar: sıfır dahil, en çok 2 ondalıklı, işaretsiz. Virgül ondalık ayracı kabul edilir. */
export function parseMeterAmount(value: string): string | null {
  const normalized = value.trim().replace(",", ".");
  return DECIMAL_2.test(normalized) ? normalized : null;
}

/** Oyun sayısı: işaretsiz tam sayı. */
export function parseGamesPlayed(value: string): number | null {
  const normalized = value.trim();
  if (!INTEGER.test(normalized)) return null;
  const numeric = Number(normalized);
  return Number.isSafeInteger(numeric) ? numeric : null;
}

/** Teorik hold %: 0–100 arası, en çok 2 ondalık. */
export function parseHoldPercent(value: string): string | null {
  const normalized = value.trim().replace(",", ".");
  if (!DECIMAL_2.test(normalized)) return null;
  return Number(normalized) <= 100 ? normalized : null;
}

/** Kupür: sıfırdan büyük, en çok 2 ondalık. */
export function parseDenomination(value: string): string | null {
  const normalized = parseMeterAmount(value);
  return normalized !== null && Number(normalized) > 0 ? normalized : null;
}

/** Makine kodu: boş olmayan, en çok 32 karakter. Sunucu büyük harfe çevirir. */
export function normalizeAssetNumber(value: string): string | null {
  const normalized = value.trim().toUpperCase();
  return normalized.length > 0 && normalized.length <= 32 ? normalized : null;
}

/** Performans aralığı: başlangıç ≤ bitiş ve en çok 31 gün (iki uç dahil). Tarihler YYYY-MM-DD. */
export function validPerformanceRange(from: string, to: string): boolean {
  const start = parseDay(from);
  const end = parseDay(to);
  if (start === null || end === null || start > end) return false;
  return (end - start) / 86_400_000 + 1 <= 31;
}

function parseDay(value: string): number | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value);
  if (!match) return null;
  const time = Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3]));
  return Number.isNaN(time) ? null : time;
}

/** <input type="datetime-local"> için yerel zaman metni (saniyesiz). */
export function toLocalInputValue(date: Date): string {
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

export interface CsvPreviewLine {
  readonly line: number;
  readonly asset: string;
  readonly readAt: string;
  readonly valid: boolean;
  readonly problems: readonly string[];
}

export interface CsvPreview {
  readonly headerProblem: "empty" | "missing" | null;
  readonly missingColumns: readonly string[];
  readonly dataRows: number;
  readonly tooManyRows: boolean;
  readonly lines: readonly CsvPreviewLine[];
  readonly validCount: number;
  readonly errorCount: number;
}

/**
 * CSV önizlemesi: sunucu ayrıştırmasıyla aynı biçim (virgülle bölme, başlık zorunlu, satır numarası 1'den, başlık 1. satır).
 * Tırnaklı alan desteklenmez; sunucu da desteklemez.
 */
export function previewCsv(csv: string): CsvPreview {
  const rows = csv.split("\n").map((l) => l.trim());
  const first = rows[0] ?? "";
  if (first.length === 0) {
    return emptyPreview("empty", []);
  }
  const header = first.replace(/^﻿/, "").split(",").map((h) => h.trim().toLowerCase());
  const missingColumns = CSV_REQUIRED_COLUMNS.filter((c) => !header.includes(c));
  if (missingColumns.length > 0) {
    return emptyPreview("missing", missingColumns);
  }

  const dataRows = rows.slice(1).map((text, index) => ({ text, line: index + 2 })).filter((r) => r.text.length > 0);
  const lines = dataRows.map((r) => checkLine(r.line, r.text, header));
  const errorCount = lines.filter((l) => !l.valid).length;
  return {
    headerProblem: null,
    missingColumns: [],
    dataRows: dataRows.length,
    tooManyRows: dataRows.length > CSV_MAX_ROWS,
    lines,
    validCount: lines.length - errorCount,
    errorCount,
  };
}

function emptyPreview(headerProblem: "empty" | "missing", missingColumns: readonly string[]): CsvPreview {
  return { headerProblem, missingColumns, dataRows: 0, tooManyRows: false, lines: [], validCount: 0, errorCount: 0 };
}

function checkLine(line: number, text: string, header: readonly string[]): CsvPreviewLine {
  const cells = text.split(",").map((c) => c.trim());
  const cell = (name: string): string => {
    const index = header.indexOf(name);
    return index >= 0 ? (cells[index] ?? "") : "";
  };
  const problems: string[] = [];
  if (cells.length !== header.length) problems.push("cellCount");
  if (cell("asset_number").length === 0) problems.push("asset");
  if (Number.isNaN(Date.parse(cell("read_at"))) || cell("read_at").length === 0) problems.push("readAt");
  for (const column of ["coin_in", "coin_out", "jackpot"] as const) {
    if (parseMeterAmount(cell(column)) === null) problems.push(`number:${column}`);
  }
  if (parseGamesPlayed(cell("games_played")) === null) problems.push("number:games_played");
  return { line, asset: cell("asset_number"), readAt: cell("read_at"), valid: problems.length === 0, problems };
}

/** Makine listesi süzgeci: metin (varlık no, konum, marka, model) ve para birimi. Büyük/küçük harf duyarsız. */
export function filterMachines<T extends { assetNumber: string; location: string; brand: string; model: string; currency: string }>(
  machines: readonly T[] | undefined,
  text: string,
  currency: string,
): T[] {
  const needle = text.trim().toLocaleLowerCase("tr-TR");
  return (machines ?? []).filter(
    (m) =>
      (currency === "" || m.currency === currency) &&
      (needle === "" || [m.assetNumber, m.location, m.brand, m.model].some((v) => v.toLocaleLowerCase("tr-TR").includes(needle))),
  );
}

/** Düzeltme farkı: eksi olabilir, en çok 2 ondalıklı. Virgül kabul edilir; "-0" sıfır sayılır. */
export function parseMeterDelta(value: string): string | null {
  const normalized = value.trim().replace(",", ".");
  if (!SIGNED_DECIMAL_2.test(normalized)) return null;
  return Number(normalized) === 0 ? "0" : normalized;
}

/** Oyun sayısı farkı: eksi olabilir, tam sayı. */
export function parseGamesDelta(value: string): number | null {
  const normalized = value.trim();
  if (!SIGNED_INTEGER.test(normalized)) return null;
  const numeric = Number(normalized);
  return Number.isSafeInteger(numeric) ? (numeric === 0 ? 0 : numeric) : null;
}

/** Düzeltmede en az bir fark sıfırdan farklı olmalı (sunucu tümü sıfır olan düzeltmeyi reddeder). */
export function hasNonZeroDelta(values: readonly (string | number | null)[]): boolean {
  return values.some((v) => v !== null && Number(v) !== 0);
}

/** Vergi oranı (el ödemesi): 0–100 arası, en çok iki ondalık. Hesap yapılmaz; sunucu tutarı hesaplar. */
export function parseTaxPercent(value: string): string | null {
  return parseHoldPercent(value);
}

/** Sayılmış çekmece tutarı (drop sayımı): sıfır dahil, işaretsiz. */
export function parseCountedAmount(value: string): string | null {
  return parseMeterAmount(value);
}

/** Fark değeri sıfır mı? Ondalık metin olarak kontrol edilir (kayan nokta kullanılmaz). */
export function isZeroAmount(value: number | string | null | undefined): boolean {
  if (value === null || value === undefined) return true;
  return /^-?0+(\.0+)?$/.test(String(value).trim());
}

/** Ters kayıt gerekçesi metni: boş değil, en çok 500 karakter. */
export function validNote(value: string, max = 500): string | null {
  const text = value.trim();
  return text.length > 0 && text.length <= max ? text : null;
}

