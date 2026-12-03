import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createCryptoService, createMarkersService } from "./markersService";

const ID = "11111111-1111-4111-8111-111111111111";
const SHIFT = "22222222-2222-4222-8222-222222222222";

describe("MarkersService", () => {
  it("markerları durum ve oyuncu süzgeciyle listeler", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/markers", body: { items: [], nextCursor: null } }]);
    await createMarkersService(testApi(fake.fetch)).list({ status: "Open", playerId: ID, cursor: null });
    const q = fake.requests[0]?.url.searchParams;
    expect(q?.get("status")).toBe("Open");
    expect(q?.get("playerId")).toBe(ID);
  });

  it("marker ister, karar verir ve ödeme alır", async () => {
    const fake = fakeFetch([
      { method: "POST", path: "/api/v1/markers", status: 201, body: { id: ID } },
      { method: "POST", path: `/api/v1/markers/${ID}/decision` },
      { method: "POST", path: `/api/v1/markers/${ID}/repayments`, body: { markerId: ID, repaymentId: ID, transactionId: ID, instrument: "Cash", amount: 50, outstanding: 0, status: "Settled" } },
    ]);
    const svc = createMarkersService(testApi(fake.fetch));
    await svc.request({ requestId: ID, playerId: ID, shiftId: SHIFT, currency: "TRY", amount: "500", dueDate: "2026-12-31", note: null, reasonCode: "MARKER" });
    await svc.decide(ID, true, "OK");
    await expect(svc.repay(ID, { repaymentId: ID, shiftId: SHIFT, instrument: "Cash", amount: "50", reasonCode: "REPAY" })).resolves.toMatchObject({ status: "Settled" });
    expect(fake.requests[0]?.body).toMatchObject({ dueDate: "2026-12-31" });
    expect(fake.requests[1]?.body).toEqual({ approve: true, reasonCode: "OK" });
  });
});

describe("CryptoService", () => {
  it("kripto alımlarını listeler, ister ve karar verir", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/crypto-purchases", body: { items: [], nextCursor: null } },
      { method: "POST", path: "/api/v1/crypto-purchases", status: 201, body: { id: ID } },
      { method: "POST", path: `/api/v1/crypto-purchases/${ID}/decision` },
    ]);
    const svc = createCryptoService(testApi(fake.fetch));
    await svc.list({ status: "Pending", cursor: "c" });
    await svc.request({ requestId: ID, playerId: ID, shiftId: SHIFT, target: "Chips", network: "BTC", txReference: null, cryptoAmount: "0.01", rate: "3000000", currency: "TRY", reasonCode: "CRYPTO" });
    await svc.decide(ID, false, "RATE_MISMATCH");
    expect(fake.requests[0]?.url.searchParams.get("cursor")).toBe("c");
    expect(fake.requests[1]?.body).toMatchObject({ network: "BTC", target: "Chips" });
    expect(fake.requests[2]?.body).toEqual({ approve: false, reasonCode: "RATE_MISMATCH" });
  });
});
