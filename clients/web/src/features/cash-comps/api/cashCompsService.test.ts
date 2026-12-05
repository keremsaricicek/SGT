import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createCashCompsService } from "./cashCompsService";

const ID = "22222222-2222-4222-8222-222222222222";

describe("CashCompsService", () => {
  it("bekleyen ödemeleri durum ve imleçle listeler", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/cash-comps", body: { items: [], nextCursor: null } }]);
    await createCashCompsService(testApi(fake.fetch)).list({ status: "Pending", cursor: "c9" });
    const q = fake.requests[0]?.url.searchParams;
    expect(q?.get("status")).toBe("Pending");
    expect(q?.get("cursor")).toBe("c9");
  });

  it("ödemeyi vardiya ve gerekçeyle yapar, kararı gönderir", async () => {
    const fake = fakeFetch([
      { method: "POST", path: `/api/v1/cash-comps/${ID}/payment`, body: { compId: ID, status: "Paid", currency: "TRY", amount: 100 } },
      { method: "POST", path: `/api/v1/cash-comps/${ID}/decision` },
    ]);
    const svc = createCashCompsService(testApi(fake.fetch));
    await expect(svc.pay(ID, ID, "COMP_PAID")).resolves.toMatchObject({ status: "Paid" });
    await svc.decide(ID, true, "WITHIN_LIMIT");
    expect(fake.requests[0]?.body).toEqual({ shiftId: ID, reasonCode: "COMP_PAID" });
    expect(fake.requests[1]?.body).toEqual({ approve: true, reasonCode: "WITHIN_LIMIT" });
  });
});
