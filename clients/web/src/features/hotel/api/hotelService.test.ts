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

  it("fiyat planı, teklif ve gece denetimi uçlarına doğru gövde ve sorgu ile gider", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/hotel/quote", body: { ratePlanId: null, currency: "TRY", nights: [], total: "0" } },
      { method: "POST", path: "/api/v1/hotel/night-audits", body: { businessDate: "2026-12-06", staysProcessed: 2, nightsPosted: 2, noShows: 0, alreadyClosed: false, closedAt: "2026-12-07T00:00:00Z" } },
      { method: "POST", path: `/api/v1/hotel/rate-plans/${ID}/seasons`, status: 201, body: { id: ID2 } },
    ]);
    const svc = createHotelService(testApi(fake.fetch));
    await svc.quote(ID, null, "2026-12-10", "2026-12-12");
    const quoteQuery = fake.requests[0]?.url.searchParams;
    expect(quoteQuery?.get("roomTypeId")).toBe(ID);
    expect(quoteQuery?.has("ratePlanId")).toBe(false);
    const audit = await svc.runNightAudit({ businessDate: "2026-12-06", reasonCode: "NIGHT" });
    expect(audit.staysProcessed).toBe(2);
    expect(fake.requests[1]?.body).toEqual({ businessDate: "2026-12-06", reasonCode: "NIGHT" });
    await svc.addRateSeason(ID, { seasonId: ID2, from: "2026-12-10", to: "2026-12-20", rate: "2500.00", minNights: 1, closedToArrival: false, closedToDeparture: false, reasonCode: "SEASON" });
    expect(fake.requests[2]?.body).toMatchObject({ seasonId: ID2, rate: "2500.00" });
  });
});

describe("HotelService misafir profili", () => {
  it("profili okur ve VIP/tercih/not alanlarını PUT ile yazar", async () => {
    const fake = fakeFetch([
      { method: "GET", path: `/api/v1/hotel/guests/${ID}/profile`, body: { guestId: ID, vipLevel: "Vip", preferences: null, notes: null } },
      { method: "PUT", path: `/api/v1/hotel/guests/${ID}/profile` },
    ]);
    const svc = createHotelService(testApi(fake.fetch));
    const profile = await svc.guestProfile(ID);
    await svc.updateGuestProfile(ID, { vipLevel: "Vvip", preferences: "Oda: yüksek kat", notes: null, reasonCode: "GUEST_PROFILE" });
    expect(profile.vipLevel).toBe("Vip");
    expect(fake.requests[1]?.method).toBe("PUT");
    expect(fake.requests[1]?.body).toEqual({ vipLevel: "Vvip", preferences: "Oda: yüksek kat", notes: null, reasonCode: "GUEST_PROFILE" });
  });
});
