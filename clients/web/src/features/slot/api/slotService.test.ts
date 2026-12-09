import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createSlotService } from "./slotService";

const MACHINE = "11111111-1111-4111-8111-111111111111";
const CORRECTION = "22222222-2222-4222-8222-222222222222";

describe("slotService", () => {
  it("sayaç okumasını makine koduyla ve idempotency anahtarıyla gönderir", async () => {
    const fake = fakeFetch([{ method: "POST", path: "/api/v1/slot/readings", status: 204 }]);
    const svc = createSlotService(testApi(fake.fetch));
    await svc.enterReading(
      {
        assetNumber: "SS-001",
        readAt: "2026-12-05T10:00:00.000Z",
        coinIn: "1250.5",
        coinOut: "300",
        jackpot: "0",
        gamesPlayed: 120,
        drop: null,
        isReset: false,
        note: null,
        reference: "ref-1",
      },
      "CORRECTION",
    );
    expect(fake.requests[0]?.body).toMatchObject({ assetNumber: "SS-001", coinIn: "1250.5", gamesPlayed: 120, reference: "ref-1", reasonCode: "CORRECTION" });
    expect(fake.requests[0]?.headers.get("X-Correlation-Id")).toBeTruthy();
  });

  it("sayaç düzeltmesini eksi farklarla slot/adjustments ucuna gönderir", async () => {
    const fake = fakeFetch([{ method: "POST", path: "/api/v1/slot/adjustments", status: 204 }]);
    await createSlotService(testApi(fake.fetch)).recordAdjustment(
      { assetNumber: "SS-001", businessDate: "2026-12-05", coinIn: "-50", coinOut: "0", jackpot: "0", gamesPlayed: -2, drop: null, note: "Sentetik", reference: "ref-adj" },
      "CORRECTION",
    );
    expect(fake.requests[0]?.body).toMatchObject({ assetNumber: "SS-001", businessDate: "2026-12-05", coinIn: "-50", gamesPlayed: -2, reference: "ref-adj", reasonCode: "CORRECTION" });
  });

  it("makine listesini sayfa sayfa okur ve son sayfada durur", async () => {
    const page = (n: number) => Array.from({ length: n }, (_, i) => ({ machineId: `m-${i}`, assetNumber: `SS-${i}` }));
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/slot/machines", body: page(3) }]);
    const machines = await createSlotService(testApi(fake.fetch)).listMachines();
    expect(machines).toHaveLength(3);
    expect(fake.requests).toHaveLength(1);
    expect(fake.requests[0]?.url.searchParams.get("take")).toBe("200");
    expect(fake.requests[0]?.url.searchParams.get("skip")).toBe("0");
  });

  it("durum düzeltmesi kararını yol kimliğiyle gönderir", async () => {
    const fake = fakeFetch([{ method: "POST", path: `/api/v1/slot/state-corrections/${CORRECTION}/decide`, status: 204 }]);
    await createSlotService(testApi(fake.fetch)).decideCorrection(CORRECTION, false, "REJECT");
    expect(fake.requests[0]?.url.pathname).toBe(`/api/v1/slot/state-corrections/${CORRECTION}/decide`);
    expect(fake.requests[0]?.body).toEqual({ approve: false, reasonCode: "REJECT" });
  });

  it("performans sorgusu tarih aralığını ve isteğe bağlı makineyi taşır", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/slot/performance", body: { rows: [], totals: [] } },
    ]);
    const svc = createSlotService(testApi(fake.fetch));
    await svc.performance("2026-12-01", "2026-12-05", null);
    await svc.performance("2026-12-01", "2026-12-05", MACHINE);
    expect(fake.requests[0]?.url.searchParams.get("from")).toBe("2026-12-01");
    expect(fake.requests[0]?.url.searchParams.has("machineId")).toBe(false);
    expect(fake.requests[1]?.url.searchParams.get("machineId")).toBe(MACHINE);
  });

  it("CSV içe aktarma raporunu döner", async () => {
    const fake = fakeFetch([
      { method: "POST", path: "/api/v1/slot/readings/import", body: { imported: 2, errors: [{ line: 3, code: "Slot.BadRow", message: "Hatalı satır" }] } },
    ]);
    const report = await createSlotService(testApi(fake.fetch)).importCsv("asset_number\nSS-1", "IMPORT");
    expect(report).toMatchObject({ imported: 2, errors: [{ line: 3 }] });
  });
});
