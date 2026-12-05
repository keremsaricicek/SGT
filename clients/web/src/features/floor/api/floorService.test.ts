import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createFloorService, signedChipDelta } from "./floorService";

const TABLE = "11111111-1111-4111-8111-111111111111";
const RATING = "22222222-2222-4222-8222-222222222222";
const REQ = "33333333-3333-4333-8333-333333333333";

describe("FloorService", () => {
  it("masaları, çalışan rating'leri ve canlı chip görünümünü okur", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/floor/tables", body: [] },
      { method: "GET", path: "/api/v1/floor/ratings/running", body: [] },
      { method: "GET", path: `/api/v1/floor/tables/${TABLE}/chips`, body: { tableId: TABLE, code: "BJ-01", currency: "TRY", isOpen: true, openingStock: 0, houseResult: 0, players: [] } },
    ]);
    const svc = createFloorService(testApi(fake.fetch));
    await svc.tables();
    await svc.runningRatings(TABLE);
    await expect(svc.tableChips(TABLE)).resolves.toMatchObject({ code: "BJ-01" });
    expect(fake.requests[1]?.url.searchParams.get("tableId")).toBe(TABLE);
  });

  it("el sonunu cihaz anahtarıyla gönderir (X-Terminal-Key)", async () => {
    const fake = fakeFetch([{ method: "POST", path: `/api/v1/floor/ratings/${RATING}/hands`, body: { entryId: REQ, handCount: 1, chipsInFront: 900, totalBet: 100 } }]);
    const out = await createFloorService(testApi(fake.fetch)).recordHand("cihaz-sirri", RATING, { requestId: REQ, bet: "100", chipDelta: "-100", reasonCode: "HAND" });
    expect(out.handCount).toBe(1);
    expect(fake.requests[0]?.headers.get("X-Terminal-Key")).toBe("cihaz-sirri");
    expect(fake.requests[0]?.body).toEqual({ requestId: REQ, bet: "100", chipDelta: "-100", reasonCode: "HAND" });
  });

  it("chip getirme/çekme ve el kayıtlarından bitirmeyi de cihaz anahtarıyla gönderir", async () => {
    const fake = fakeFetch([
      { method: "POST", path: `/api/v1/floor/ratings/${RATING}/chips`, body: { entryId: REQ, handCount: 1, chipsInFront: 1500, totalBet: 100 } },
      { method: "POST", path: `/api/v1/floor/ratings/${RATING}/finish-from-hands` },
    ]);
    const svc = createFloorService(testApi(fake.fetch));
    await svc.adjustChips("k", RATING, { requestId: REQ, chipDelta: "600", reasonCode: "CHIPS_IN" });
    await svc.finishFromHands("k", RATING, "SEAT_LEFT");
    expect(fake.requests.every((r) => r.headers.get("X-Terminal-Key") === "k")).toBe(true);
  });

  it("kazanç/kayıp seçimini işaretli chip değişimine çevirir", () => {
    expect(signedChipDelta("win", "150,5")).toBe("150.5");
    expect(signedChipDelta("loss", "150")).toBe("-150");
    expect(signedChipDelta("loss", "0")).toBeNull();
    expect(signedChipDelta("win", "-5")).toBeNull();
  });
});
