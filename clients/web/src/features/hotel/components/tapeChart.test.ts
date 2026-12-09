import { describe, expect, it } from "vitest";
import { addDays, buildTapeRows, clipToWindow, dayNumber, isoFromDayNumber, placeSpans } from "./tapeChart";

describe("oda planı hesapları", () => {
  it("gün dizini saat dilimi kaymadan gidip gelir", () => {
    expect(addDays("2026-12-07", 1)).toBe("2026-12-08");
    expect(addDays("2026-12-31", 1)).toBe("2027-01-01");
    expect(isoFromDayNumber(dayNumber("2026-02-28") + 1)).toBe("2026-03-01");
  });

  it("çakışmayan bloklar aynı şeride, çakışanlar ayrı şeride gider", () => {
    const { placed, lanes } = placeSpans([
      { id: "a", start: 0, end: 3 },
      { id: "b", start: 3, end: 5 },
      { id: "c", start: 1, end: 4 },
    ]);
    const lane = Object.fromEntries(placed.map((p) => [p.id, p.lane]));
    expect(lane.a).toBe(0);
    expect(lane.b).toBe(0);
    expect(lane.c).toBe(1);
    expect(lanes).toBe(2);
  });

  it("pencere dışındaki blok kırpılır ya da elenir", () => {
    const window = dayNumber("2026-12-07");
    expect(clipToWindow({ id: "x", start: window - 5, end: window + 2 }, window, 14)).toEqual({ id: "x", start: window, end: window + 2 });
    expect(clipToWindow({ id: "y", start: window - 5, end: window }, window, 14)).toBeNull();
  });
});


describe("oda planı satırları", () => {
  const rooms = [
    { id: "r2", number: "10", floor: 1, roomTypeId: "t", active: true },
    { id: "r1", number: "2", floor: 1, roomTypeId: "t", active: true },
    { id: "r3", number: "5", floor: 2, roomTypeId: "t", active: false },
  ];

  it("odalar kat ve numara sırasıyla, pasif odalar dışarıda", () => {
    const rows = buildTapeRows([], rooms, "2026-12-07", 7);
    expect(rows.map((r) => r.roomId)).toEqual(["r1", "r2"]);
  });

  it("iptal edilen konaklama çizilmez, pencereye taşan konaklama kırpılır, atanmamışlar ayrı satırda", () => {
    const rows = buildTapeRows(
      [
        { id: "a", roomId: "r1", roomTypeId: "t", arrival: "2026-12-05", departure: "2026-12-09", status: "CheckedIn" },
        { id: "b", roomId: "r1", roomTypeId: "t", arrival: "2026-12-08", departure: "2026-12-10", status: "Cancelled" },
        { id: "c", roomId: null, roomTypeId: "t", arrival: "2026-12-07", departure: "2026-12-08", status: "Approved" },
      ],
      rooms,
      "2026-12-07",
      7,
    );
    const r1 = rows.find((r) => r.roomId === "r1")!;
    expect(r1.blocks).toEqual([expect.objectContaining({ reservationId: "a", start: 0, end: 2, lane: 0 })]);
    const unassigned = rows.find((r) => r.roomId === null)!;
    expect(unassigned.blocks[0]).toEqual(expect.objectContaining({ reservationId: "c", start: 0, end: 1 }));
  });

  it("çakışan konaklamalar ayrı şeritlere gider", () => {
    const rows = buildTapeRows(
      [
        { id: "a", roomId: "r2", roomTypeId: "t", arrival: "2026-12-07", departure: "2026-12-10", status: "Approved" },
        { id: "b", roomId: "r2", roomTypeId: "t", arrival: "2026-12-08", departure: "2026-12-09", status: "Approved" },
      ],
      rooms,
      "2026-12-07",
      7,
    );
    const r2 = rows.find((r) => r.roomId === "r2")!;
    expect(r2.lanes).toBe(2);
  });
});
