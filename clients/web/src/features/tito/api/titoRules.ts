/** TITO ekranlarının saf yardımcıları: tarih/saat biçimi ve geçerlilik süresi. Hesap yapılmaz. */

/** Yerel "yyyy-mm-ddThh:mm" metnini ISO (UTC) zamana çevirir; geçersizse null. */
export function localInputToIso(value: string): string | null {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? null : date.toISOString();
}

/** Şimdiki yerel zamanın datetime-local biçimi. */
export function nowLocalInput(now: Date = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}T${pad(now.getHours())}:${pad(now.getMinutes())}`;
}

/** Yerel gün başı/sonu (ISO). Gün metni "yyyy-mm-dd". */
export function dayRangeIso(from: string, to: string): { from: string; to: string } | null {
  const start = new Date(`${from}T00:00:00`);
  const end = new Date(`${to}T23:59:59.999`);
  if (Number.isNaN(start.getTime()) || Number.isNaN(end.getTime()) || start > end) return null;
  return { from: start.toISOString(), to: end.toISOString() };
}

export function todayDate(now: Date = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}

/** Geçerlilik günü: boş → null (sunucu varsayılanı); geçersiz → undefined; geçerli → 1..3650 tam sayı. */
export function parseValidityDays(raw: string): number | null | undefined {
  const value = raw.trim();
  if (value === "") return null;
  if (!/^\d{1,4}$/.test(value)) return undefined;
  const days = Number(value);
  return days >= 1 && days <= 3650 ? days : undefined;
}
