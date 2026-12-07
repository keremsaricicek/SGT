import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createTaxAndCasinoLinkService } from "./taxAndCasinoLinkService";

const ID = "22222222-2222-4222-8222-222222222222";

describe("TaxAndCasinoLinkService", () => {
  it("vergi önerisini metin oranla gönderir ve imleci çözer", async () => {
    const fake = fakeFetch([
      { method: "POST", path: "/api/v1/hotel/settings/tax/proposals", status: 201, body: { id: ID } },
      { method: "GET", path: "/api/v1/hotel/unmatched-charges", body: { items: [], nextBeforeAt: null, nextBeforeId: null } },
    ]);
    const svc = createTaxAndCasinoLinkService(testApi(fake.fetch));
    await svc.proposeTaxRate(ID, "18.5", "RATE_CHANGE");
    await svc.unmatched("Pending", `2026-12-07T10:00:00Z|${ID}`);
    expect(fake.requests[0]?.body).toEqual({ proposalId: ID, ratePercent: "18.5", reasonCode: "RATE_CHANGE" });
    expect(fake.requests[1]?.url.searchParams.get("beforeId")).toBe(ID);
    expect(fake.requests[1]?.url.searchParams.get("status")).toBe("Pending");
  });
});
