import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createPlayerAccountsService, decisionEndpointFor } from "./playerAccountsService";

const PID = "11111111-1111-4111-8111-111111111111";
const SHIFT = "22222222-2222-4222-8222-222222222222";
const RID = "33333333-3333-4333-8333-333333333333";

describe("PlayerAccountsService", () => {
  it("hesabı ve hareketleri tür süzgeciyle okur", async () => {
    const fake = fakeFetch([
      { method: "GET", path: `/api/v1/player-accounts/${PID}`, body: { playerId: PID, balances: [] } },
      { method: "GET", path: `/api/v1/player-accounts/${PID}/transactions`, body: { items: [], nextCursor: null } },
    ]);
    const svc = createPlayerAccountsService(testApi(fake.fetch));
    await svc.account(PID);
    await svc.transactions(PID, { kind: "BuyIn", cursor: "c2" });
    expect(fake.requests[1]?.url.searchParams.get("kind")).toBe("BuyIn");
    expect(fake.requests[1]?.url.searchParams.get("cursor")).toBe("c2");
  });

  it("buy-in, cash-out ve plak bozdurmayı kendi uçlarına gönderir", async () => {
    const result = { transactionId: RID, kind: "BuyIn", status: "Approved", instrument: "Chips", currency: "TRY", amount: 100, movements: [] };
    const fake = fakeFetch([
      { method: "POST", path: `/api/v1/player-accounts/${PID}/buy-ins`, body: result },
      { method: "POST", path: `/api/v1/player-accounts/${PID}/cash-outs`, body: result },
      { method: "POST", path: `/api/v1/player-accounts/${PID}/plaque-exchanges`, body: result },
    ]);
    const svc = createPlayerAccountsService(testApi(fake.fetch));
    const cage = { requestId: RID, shiftId: SHIFT, instrument: "Chips" as const, currency: "TRY", amount: "100", reasonCode: "BUY_IN" };
    await svc.buyIn(PID, cage);
    await svc.cashOut(PID, cage);
    await svc.exchangePlaque(PID, { requestId: RID, tableCode: "BJ-01", currency: "TRY", amount: "50", reasonCode: "PLAQUE" });
    expect(fake.requests.map((r) => r.url.pathname.split("/").pop())).toEqual(["buy-ins", "cash-outs", "plaque-exchanges"]);
    expect(fake.requests[2]?.body).toMatchObject({ tableCode: "BJ-01" });
  });

  it("discount isteği ve kararını gönderir; karar ucunu işlem türüne göre seçer", async () => {
    expect(decisionEndpointFor("Discount")).toBe("discount");
    expect(decisionEndpointFor("ChipAdjustment")).toBe("chipAdjustment");
    expect(decisionEndpointFor("BuyIn")).toBeNull();
    const fake = fakeFetch([
      { method: "POST", path: `/api/v1/player-accounts/${PID}/discounts`, status: 201, body: { id: RID } },
      { method: "POST", path: `/api/v1/player-accounts/discounts/${RID}/decision` },
      { method: "POST", path: `/api/v1/player-accounts/chip-adjustments/${RID}/decision` },
    ]);
    const svc = createPlayerAccountsService(testApi(fake.fetch));
    await svc.requestDiscount(PID, { requestId: RID, currency: "TRY", amount: "10", note: null, reasonCode: "LOSS_DISCOUNT" });
    await svc.decide("Discount", RID, true, "OK");
    await svc.decide("ChipAdjustment", RID, false, "NO");
    expect(fake.requests[1]?.body).toEqual({ approve: true, reasonCode: "OK" });
    expect(fake.requests[2]?.url.pathname).toContain("chip-adjustments");
  });

  it("mutabakat, reddedilen eller ve yeniden uygulamayı çağırır", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/player-accounts/reconciliation", body: { from: "", to: "", lines: [], playerBalances: [], balanced: true } },
      { method: "GET", path: "/api/v1/player-accounts/rejected-hands", body: { items: [], nextCursor: null } },
      { method: "POST", path: `/api/v1/player-accounts/rejected-hands/${RID}/reapply` },
    ]);
    const svc = createPlayerAccountsService(testApi(fake.fetch));
    await svc.reconciliation({ from: "2026-12-01T00:00:00.000Z", to: null });
    await svc.rejectedHands({ status: "Retryable", cursor: null });
    await svc.reapply(RID, "TABLE_FUNDED");
    expect(fake.requests[0]?.url.searchParams.get("from")).toBe("2026-12-01T00:00:00.000Z");
    expect(fake.requests[0]?.url.searchParams.get("to")).toBeNull();
    expect(fake.requests[1]?.url.searchParams.get("status")).toBe("Retryable");
    expect(fake.requests[2]?.body).toEqual({ reasonCode: "TABLE_FUNDED" });
  });
});
