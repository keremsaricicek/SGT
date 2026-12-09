/** Otel gelir yönetimi ve pickup raporları için para birimi bazında özet (saf hesap, sunucu toplamı yerine satırlardan). */

export interface ColumnRef {
  readonly key: string;
}

export interface RevenueMgmtSummary {
  readonly currency: string;
  readonly rooms: number;
  readonly occupied: number;
  /** Doluluk yüzdesi; satılabilir oda yoksa null. */
  readonly occupancy: number | null;
  readonly roomRevenue: number;
  /** Ortalama oda geliri (dolu oda başına); dolu oda yoksa null. */
  readonly adr: number | null;
  /** Satılabilir oda başına oda geliri; satılabilir oda yoksa null. */
  readonly revpar: number | null;
}

export interface PickupSummary {
  readonly currency: string;
  readonly reservations: number;
  readonly roomNights: number;
  readonly revenue: number;
  readonly avgRate: number | null;
}

type Row = readonly string[];

const round2 = (value: number): number => Math.round(value * 100) / 100;

function columnIndex(columns: readonly ColumnRef[], key: string): number {
  return columns.findIndex((c) => c.key === key);
}

function num(row: Row, index: number): number {
  if (index < 0) return 0;
  const value = Number(row[index]);
  return Number.isFinite(value) ? value : 0;
}

function currencies(columns: readonly ColumnRef[], rows: readonly Row[]): string[] {
  const index = columnIndex(columns, "currency");
  const set = new Set<string>();
  for (const row of rows) {
    const code = row[index] ?? "";
    // "-" sunucunun veri yokken kullandığı yer tutucudur; özete girmez.
    if (code && code !== "-") set.add(code);
  }
  return [...set].sort();
}

/** Gelir yönetimi: toplam satılabilir/dolu oda, net oda geliri; doluluk, ADR ve RevPAR para birimi başına. */
export function summarizeRevenueMgmt(columns: readonly ColumnRef[], rows: readonly Row[]): RevenueMgmtSummary[] {
  const ci = columnIndex(columns, "currency");
  const ri = columnIndex(columns, "rooms");
  const oi = columnIndex(columns, "occupied");
  const vi = columnIndex(columns, "roomRevenue");
  return currencies(columns, rows).map((currency) => {
    const mine = rows.filter((r) => r[ci] === currency);
    const rooms = mine.reduce((sum, r) => sum + num(r, ri), 0);
    const occupied = mine.reduce((sum, r) => sum + num(r, oi), 0);
    const roomRevenue = round2(mine.reduce((sum, r) => sum + num(r, vi), 0));
    return {
      currency,
      rooms,
      occupied,
      occupancy: rooms > 0 ? round2((occupied / rooms) * 100) : null,
      roomRevenue,
      adr: occupied > 0 ? round2(roomRevenue / occupied) : null,
      revpar: rooms > 0 ? round2(roomRevenue / rooms) : null,
    };
  });
}

/** Pickup: rezervasyon, oda gecesi ve rezerve oda geliri; ortalama gecelik para birimi bazında. */
export function summarizePickup(columns: readonly ColumnRef[], rows: readonly Row[]): PickupSummary[] {
  const ci = columnIndex(columns, "currency");
  const ai = columnIndex(columns, "reservations");
  const ni = columnIndex(columns, "roomNights");
  const vi = columnIndex(columns, "revenue");
  return currencies(columns, rows).map((currency) => {
    const mine = rows.filter((r) => r[ci] === currency);
    const roomNights = mine.reduce((sum, r) => sum + num(r, ni), 0);
    const revenue = round2(mine.reduce((sum, r) => sum + num(r, vi), 0));
    return {
      currency,
      reservations: mine.reduce((sum, r) => sum + num(r, ai), 0),
      roomNights,
      revenue,
      avgRate: roomNights > 0 ? round2(revenue / roomNights) : null,
    };
  });
}
