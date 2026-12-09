import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { canDecideClose, createSurveillanceService } from "./surveillanceService";

const ME = "11111111-1111-4111-8111-111111111111";
const OTHER = "22222222-2222-4222-8222-222222222222";
const INCIDENT = "33333333-3333-4333-8333-333333333333";

describe("canDecideClose", () => {
  it("kapatma talebini isteyen kişi kendi talebine karar veremez", () => {
    expect(canDecideClose({ status: "ClosePending", closeRequestedBy: ME }, ME)).toBe(false);
    expect(canDecideClose({ status: "ClosePending", closeRequestedBy: OTHER }, ME)).toBe(true);
  });

  it("bekleyen kapatma talebi yoksa karar düğmesi yok", () => {
    expect(canDecideClose({ status: "Open", closeRequestedBy: null }, ME)).toBe(false);
    expect(canDecideClose({ status: "Closed", closeRequestedBy: OTHER }, ME)).toBe(false);
  });
});

describe("SurveillanceService", () => {
  it("liste filtrelerini ve imleci sorguya koyar, boş filtreleri atlar", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/audit/incidents", body: { items: [], nextCursor: null } }]);
    await createSurveillanceService(testApi(fake.fetch)).list({ status: "Open", category: "" }, "abc|def");
    const query = fake.requests[0]?.url.searchParams;
    expect(query?.get("status")).toBe("Open");
    expect(query?.has("category")).toBe(false);
    expect(query?.get("cursor")).toBe("abc|def");
  });

  it("kapatma kararını ayrı uçta, gerekçe koduyla gönderir", async () => {
    const fake = fakeFetch([{ method: "POST", path: `/api/v1/audit/incidents/${INCIDENT}/close-decision` }]);
    await createSurveillanceService(testApi(fake.fetch)).decideClose(INCIDENT, true, "DORT_GOZ");
    expect(fake.requests[0]?.body).toEqual({ approve: true, reasonCode: "DORT_GOZ" });
  });
});
