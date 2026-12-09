import { describe, expect, it } from "vitest";
import { summarizePickup, summarizeRevenueMgmt } from "./revenueSummary";

const REVENUE_COLUMNS = [
  { key: "date" }, { key: "currency" }, { key: "rooms" }, { key: "occupied" }, { key: "occupancy" }, { key: "roomRevenue" }, { key: "adr" }, { key: "revpar" },
];

describe("gelir yönetimi özeti", () => {
  it("doluluk, ADR ve RevPAR'ı para birimi başına toplamdan hesaplar", () => {
    const rows = [
      ["2026-12-01", "EUR", "10", "5", "50.00", "1000.00", "200.00", "100.00"],
      ["2026-12-02", "EUR", "10", "10", "100.00", "1500.00", "150.00", "150.00"],
      ["2026-12-01", "TRY", "4", "2", "50.00", "300.00", "150.00", "75.00"],
    ];
    const [eur, tryRow] = summarizeRevenueMgmt(REVENUE_COLUMNS, rows);
    expect(eur).toEqual({ currency: "EUR", rooms: 20, occupied: 15, occupancy: 75, roomRevenue: 2500, adr: 166.67, revpar: 125 });
    expect(tryRow?.currency).toBe("TRY");
    expect(tryRow?.adr).toBe(150);
  });

  it("satılabilir oda yoksa oran boş kalır, '-' para birimi özete girmez", () => {
    const rows = [["2026-12-01", "-", "0", "0", "", "0.00", "", ""]];
    expect(summarizeRevenueMgmt(REVENUE_COLUMNS, rows)).toEqual([]);
    const [only] = summarizeRevenueMgmt(REVENUE_COLUMNS, [["2026-12-01", "USD", "0", "0", "", "0.00", "", ""]]);
    expect(only?.occupancy).toBeNull();
    expect(only?.adr).toBeNull();
    expect(only?.revpar).toBeNull();
  });
});

describe("pickup özeti", () => {
  it("rezervasyon, oda gecesi ve ortalama gecelik hesaplar", () => {
    const columns = [{ key: "bookingDate" }, { key: "currency" }, { key: "reservations" }, { key: "roomNights" }, { key: "revenue" }, { key: "avgRate" }];
    const rows = [
      ["2026-12-01", "EUR", "2", "4", "800.00", "200.00"],
      ["2026-12-03", "EUR", "1", "2", "200.00", "100.00"],
    ];
    expect(summarizePickup(columns, rows)).toEqual([{ currency: "EUR", reservations: 3, roomNights: 6, revenue: 1000, avgRate: 166.67 }]);
  });
});
