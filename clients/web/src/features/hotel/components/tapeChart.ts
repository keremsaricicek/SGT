/** Oda planı (tape chart) saf hesapları: gün dizinleri, bloklara şerit (lane) atama. Bileşen bu fonksiyonları kullanır. */

const DAY_MS = 86_400_000;

/** Yerel takvim günü (YYYY-MM-DD) → UTC gün sayısı. Saat dilimi kayması olmaz. */
export function dayNumber(isoDate: string): number {
  const [y = 1970, m = 1, d = 1] = isoDate.split("-").map(Number);
  return Math.floor(Date.UTC(y, m - 1, d) / DAY_MS);
}

export function isoFromDayNumber(day: number): string {
  return new Date(day * DAY_MS).toISOString().slice(0, 10);
}

export function addDays(isoDate: string, days: number): string {
  return isoFromDayNumber(dayNumber(isoDate) + days);
}

export interface Span {
  readonly id: string;
  /** Başlangıç gün dizini (dahil). */
  readonly start: number;
  /** Bitiş gün dizini (hariç): çıkış günü blokta yer kaplamaz. */
  readonly end: number;
}

export interface PlacedSpan extends Span {
  readonly lane: number;
}

/** Çakışan blokları üst üste değil yan yana şeritlere dağıtır (açgözlü atama, başlangıca göre sıralı). */
export function placeSpans(spans: readonly Span[]): { placed: PlacedSpan[]; lanes: number } {
  const sorted = [...spans].sort((a, b) => a.start - b.start || a.end - b.end || a.id.localeCompare(b.id));
  const laneEnds: number[] = [];
  const placed: PlacedSpan[] = sorted.map((span) => {
    let lane = laneEnds.findIndex((end) => end <= span.start);
    if (lane === -1) {
      lane = laneEnds.length;
      laneEnds.push(span.end);
    } else {
      laneEnds[lane] = span.end;
    }
    return { ...span, lane };
  });
  return { placed, lanes: laneEnds.length };
}

/** Gün aralığına (from + days) kırpılmış blok: görünür başlangıç ve uzunluk; görünmüyorsa null. */
export function clipToWindow(span: Span, windowStart: number, days: number): Span | null {
  const start = Math.max(span.start, windowStart);
  const end = Math.min(span.end, windowStart + days);
  return end > start ? { id: span.id, start, end } : null;
}

export const INACTIVE_STATUSES: ReadonlySet<string> = new Set(["Cancelled", "NoShow", "Rejected"]);

export interface TapeReservation {
  readonly id: string;
  readonly roomId: string | null;
  readonly roomTypeId: string;
  readonly arrival: string;
  readonly departure: string;
  readonly status: string;
}

export interface TapeRoom {
  readonly id: string;
  readonly number: string;
  readonly floor: number | string;
  readonly roomTypeId: string;
  readonly active: boolean;
}

export interface TapeBlock {
  readonly reservationId: string;
  readonly roomTypeId: string;
  readonly status: string;
  readonly arrival: string;
  readonly departure: string;
  /** Pencere içinde başlangıç sütunu (0 tabanlı). */
  readonly start: number;
  /** Pencere içinde bitiş sütunu (hariç). */
  readonly end: number;
  readonly lane: number;
}

export interface TapeRow {
  /** Oda kimliği; atanmamış konaklamalar için null. */
  readonly roomId: string | null;
  readonly lanes: number;
  readonly blocks: readonly TapeBlock[];
}

/** Oda × gün planının satırları: aktif odalar (kat, numara sırasıyla) ve varsa atanmamış konaklamalar. */
export function buildTapeRows(
  reservations: readonly TapeReservation[],
  rooms: readonly TapeRoom[],
  windowStart: string,
  days: number,
): TapeRow[] {
  const origin = dayNumber(windowStart);
  const roomIds = new Set(rooms.map((r) => r.id));
  const byRoom = new Map<string | null, { reservation: TapeReservation; span: Span }[]>();
  for (const reservation of reservations) {
    if (INACTIVE_STATUSES.has(reservation.status)) continue;
    if (reservation.roomId !== null && !roomIds.has(reservation.roomId)) continue;
    const span = clipToWindow({ id: reservation.id, start: dayNumber(reservation.arrival) - origin, end: dayNumber(reservation.departure) - origin }, 0, days);
    if (!span) continue;
    const key = reservation.roomId;
    byRoom.set(key, [...(byRoom.get(key) ?? []), { reservation, span }]);
  }
  const sortedRooms = [...rooms].filter((r) => r.active).sort((a, b) => Number(a.floor) - Number(b.floor) || a.number.localeCompare(b.number, undefined, { numeric: true }));
  const keys: (string | null)[] = [...sortedRooms.map((r) => r.id)];
  if (byRoom.has(null)) keys.push(null);
  return keys.map((roomId) => {
    const items = byRoom.get(roomId) ?? [];
    const { placed, lanes } = placeSpans(items.map((i) => i.span));
    const byId = new Map(items.map((i) => [i.reservation.id, i.reservation]));
    const blocks: TapeBlock[] = placed.flatMap((p) => {
      const reservation = byId.get(p.id);
      if (!reservation) return [];
      return [
        {
          reservationId: reservation.id,
          roomTypeId: reservation.roomTypeId,
          status: reservation.status,
          arrival: reservation.arrival,
          departure: reservation.departure,
          start: p.start,
          end: p.end,
          lane: p.lane,
        },
      ];
    });
    return { roomId, lanes, blocks };
  });
}
