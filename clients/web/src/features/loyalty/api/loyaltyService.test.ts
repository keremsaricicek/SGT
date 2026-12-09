import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createLoyaltyService, decodeCompCursor, encodeCompCursor } from "./loyaltyService";

const ID = "11111111-1111-4111-8111-111111111111";

describe("LoyaltyService", () => {
  it("doğrudan comp listesini imleçle ister; imleç zaman+kimlikten oluşur", async () => {
    const cursor = encodeCompCursor("2026-12-03T10:00:00Z", ID);
    expect(decodeCompCursor(cursor)).toEqual({ beforeAt: "2026-12-03T10:00:00Z", beforeId: ID });
    expect(decodeCompCursor("bozuk")).toBeNull();
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/loyalty/direct-comps", body: { items: [], nextBeforeAt: "2026-12-02T10:00:00Z", nextBeforeId: ID } }]);
    const page = await createLoyaltyService(testApi(fake.fetch)).directComps({ status: "Pending", cursor });
    expect(fake.requests[0]?.url.searchParams.get("status")).toBe("Pending");
    expect(fake.requests[0]?.url.searchParams.get("beforeId")).toBe(ID);
    expect(decodeCompCursor(page.nextCursor ?? "")).toEqual({ beforeAt: "2026-12-02T10:00:00Z", beforeId: ID });
  });

  it("son sayfada imleç null olur", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/loyalty/direct-comps", body: { items: [], nextBeforeAt: null, nextBeforeId: null } }]);
    const page = await createLoyaltyService(testApi(fake.fetch)).directComps({ cursor: null });
    expect(page.nextCursor).toBeNull();
  });

  it("doğrudan comp verir ve karar uygular", async () => {
    const fake = fakeFetch([
      { method: "POST", path: "/api/v1/loyalty/direct-comps", status: 201, body: { id: ID } },
      { method: "POST", path: `/api/v1/loyalty/direct-comps/${ID}/decision` },
    ]);
    const svc = createLoyaltyService(testApi(fake.fetch));
    await svc.giveComp({ compId: ID, playerId: ID, kind: "Food", currency: "TRY", amount: "250", text: "Akşam yemeği", reasonCode: "VIP" });
    await svc.decideComp(ID, true, "OK");
    expect(fake.requests[0]?.body).toMatchObject({ kind: "Food", text: "Akşam yemeği" });
    expect(fake.requests[1]?.body).toEqual({ approve: true, reasonCode: "OK" });
  });

  it("comp politikası ve kuralları okur, öner ve onaylar", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/loyalty/comp-policy", body: { maxPerComp: 500, approvalThreshold: 200, dailyUserLimit: 1000 } },
      { method: "GET", path: "/api/v1/loyalty/rules", body: { version: 2, tryPerPoint: 10 } },
      { method: "POST", path: "/api/v1/loyalty/comp-policy/proposals", status: 201, body: { id: ID } },
      { method: "POST", path: `/api/v1/loyalty/comp-policy/proposals/${ID}/decision` },
      { method: "POST", path: "/api/v1/loyalty/rules/proposals", status: 201, body: { id: ID } },
      { method: "POST", path: `/api/v1/loyalty/rules/proposals/${ID}/decision` },
      { method: "POST", path: "/api/v1/loyalty/jobs/expire-points", body: { accountsChecked: 3, accountsExpired: 1, pointsExpired: 40 } },
    ]);
    const svc = createLoyaltyService(testApi(fake.fetch));
    await svc.policy();
    await expect(svc.rules()).resolves.toMatchObject({ version: 2 });
    await svc.proposePolicy({ proposalId: ID, maxPerComp: "500", approvalThreshold: "200", dailyUserLimit: "1000", reasonCode: "POLICY" });
    await svc.decidePolicy(ID, true, "OK");
    await svc.proposeRules({ proposalId: ID, tryPerPoint: "10", minRedeemPoints: 100, maxRedeemPoints: 5000, silverFrom: 1000, goldFrom: 5000, platinumFrom: 20000, expiryMonths: 12, reasonCode: "RULES" });
    await svc.decideRules(ID, false, "NO");
    await expect(svc.expirePoints({ day: "2026-12-03", batchSize: null, reasonCode: "EXPIRY" })).resolves.toMatchObject({ pointsExpired: 40 });
    expect(fake.requests.filter((r) => r.method === "POST")).toHaveLength(5);
  });
});

describe("puan düzeltme", () => {
  it("miktarı işaretli tam sayı olarak ayrıştırır; sıfır ve ondalık geçersizdir", async () => {
    const { parsePointsDelta } = await import("./loyaltyService");
    expect(parsePointsDelta("-500")).toBe(-500);
    expect(parsePointsDelta("+20")).toBe(20);
    expect(parsePointsDelta("0")).toBeNull();
    expect(parsePointsDelta("1.5")).toBeNull();
  });
});

describe("bekleyen öneriler", () => {
  it("sunucudan Pending listelerini çeker; karar formu kimlik yazdırmaz", async () => {
    const base = { requestedAt: "2026-12-04T10:00:00Z", requestedBy: ID, status: "Pending", decidedBy: null, decidedAt: null };
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/loyalty/rules/proposals", body: { items: [{ ...base, proposalId: ID, baseVersion: 1, tryPerPoint: 10, minRedeemPoints: 100, maxRedeemPoints: 5000, silverFrom: 1000, goldFrom: 5000, platinumFrom: 20000, expiryMonths: 12 }], nextBeforeAt: null, nextBeforeId: null } },
      { method: "GET", path: "/api/v1/loyalty/comp-policy/proposals", body: { items: [{ ...base, proposalId: ID, maxPerComp: 500, approvalThreshold: 200, dailyUserLimit: 1000 }], nextBeforeAt: null, nextBeforeId: null } },
      { method: "GET", path: "/api/v1/loyalty/adjustments", body: { items: [{ id: ID, playerId: ID, points: -50, text: "Düzeltme", status: "Pending", requestedAt: "2026-12-04T10:00:00Z", requestedBy: ID, decidedBy: null, decidedAt: null }], nextBeforeAt: null, nextBeforeId: null } },
    ]);
    const svc = createLoyaltyService(testApi(fake.fetch));
    expect((await svc.pendingRuleProposals())[0]).toMatchObject({ id: ID });
    expect((await svc.pendingPolicyProposals())[0]?.summary).toBe("500 · 200 · 1000");
    expect((await svc.pendingAdjustments())[0]?.summary).toBe("-50 · Düzeltme");
    expect(fake.requests.every((r) => r.url.searchParams.get("status") === "Pending")).toBe(true);
  });
});
