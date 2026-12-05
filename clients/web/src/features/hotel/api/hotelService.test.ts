import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createHotelService, decodeHotelCursor, encodeHotelCursor } from "./hotelService";

const ID = "22222222-2222-4222-8222-222222222222";
const ID2 = "33333333-3333-4333-8333-333333333333";

describe("HotelService", () => {
  it("rezervasyon imlecini beforeAt/beforeId çiftine çevirir ve geri çözer", async () => {
    const cursor = encodeHotelCursor("2026-12-05T10:00:00Z", ID);
    expect(decodeHotelCursor(cursor)).toEqual({ at: "2026-12-05T10:00:00Z", id: ID });
    expect(decodeHotelCursor("bozuk")).toBeNull();

    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/hotel/reservations", body: { items: [], nextBeforeAt: "2026-12-04T10:00:00Z", nextBeforeId: ID2 } },
    ]);
    const page = await createHotelService(testApi(fake.fetch)).reservations({ status: "Requested", arrivalFrom: "2026-12-01" }, cursor);
    const q = fake.requests[0]?.url.searchParams;
    expect(q?.get("status")).toBe("Requested");
    expect(q?.get("arrivalFrom")).toBe("2026-12-01");
    expect(q?.get("beforeAt")).toBe("2026-12-05T10:00:00Z");
    expect(q?.get("beforeId")).toBe(ID);
    expect(page.nextCursor).toBe(encodeHotelCursor("2026-12-04T10:00:00Z", ID2));
  });

  it("folyo kalemi ve tahsilat, dört göz iptal kararı doğru uçlara gider", async () => {
    const fake = fakeFetch([
      { method: "POST", path: `/api/v1/hotel/folios/${ID}/charges`, status: 201, body: { id: ID2 } },
      { method: "POST", path: `/api/v1/hotel/folios/${ID}/payments`, body: { status: "Applied" } },
      { method: "POST", path: `/api/v1/hotel/folios/${ID}/reversals/${ID2}/decision` },
    ]);
    const svc = createHotelService(testApi(fake.fetch));
    await svc.postCharge(ID, { entryId: ID2, kind: "Spa", amount: "150.00", description: "Masaj", reasonCode: "ORDER" });
    await svc.takePayment(ID, { paymentId: ID2, method: "Card", amount: "150.00", currency: "TRY", isDeposit: false, reasonCode: "PAYMENT" });
    await svc.decideReversal(ID, ID2, true, "MANAGER_REQUEST");
    expect(fake.requests[0]?.body).toMatchObject({ kind: "Spa", amount: "150.00" });
    expect(fake.requests[1]?.body).toMatchObject({ method: "Card", isDeposit: false });
    expect(fake.requests[2]?.body).toEqual({ approve: true, reasonCode: "MANAGER_REQUEST" });
  });

  it("kat hizmeti işlemi doğru oda uç noktasını çağırır", async () => {
    const fake = fakeFetch([
      { method: "POST", path: `/api/v1/hotel/rooms/${ID}/housekeeping/start` },
      { method: "POST", path: `/api/v1/hotel/rooms/${ID}/housekeeping/inspect` },
    ]);
    const svc = createHotelService(testApi(fake.fetch));
    await svc.housekeeping(ID, "start", "ROOM_SETUP");
    await svc.housekeeping(ID, "inspect", "CORRECTION");
    expect(fake.requests.map((r) => r.url.pathname)).toEqual([
      `/api/v1/hotel/rooms/${ID}/housekeeping/start`,
      `/api/v1/hotel/rooms/${ID}/housekeeping/inspect`,
    ]);
  });
});
