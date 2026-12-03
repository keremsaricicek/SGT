import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createFacilitySettingsService, parseSettingDocument } from "./facilitySettingsService";

const ID = "33333333-3333-4333-8333-333333333333";

describe("FacilitySettingsService", () => {
  it("geçerli ayarları ve önerileri okur", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/settings/finance", body: { items: [{ scope: "Vault", version: 1, isDefault: true, document: "{}", approvedAt: null, approvedBy: null }] } },
      { method: "GET", path: "/api/v1/settings/finance/proposals", body: { items: [], nextCursor: null } },
    ]);
    const svc = createFacilitySettingsService(testApi(fake.fetch));
    await expect(svc.current()).resolves.toMatchObject({ items: [{ scope: "Vault" }] });
    await svc.proposals({ status: "Pending", cursor: null });
    expect(fake.requests[1]?.url.searchParams.get("status")).toBe("Pending");
  });

  it("öneriyi JSON belgesiyle gönderir, kararı verir", async () => {
    const fake = fakeFetch([
      { method: "POST", path: "/api/v1/settings/finance/proposals", status: 201, body: { id: ID } },
      { method: "POST", path: `/api/v1/settings/finance/proposals/${ID}/decision` },
    ]);
    const svc = createFacilitySettingsService(testApi(fake.fetch));
    await svc.propose({ requestId: ID, scope: "Vault", document: { limit: 5 }, note: null, reasonCode: "POLICY_CHANGE" });
    await svc.decide(ID, true, "POLICY_CHANGE");
    expect(fake.requests[0]?.body).toMatchObject({ scope: "Vault", document: { limit: 5 } });
    expect(fake.requests[1]?.body).toEqual({ approve: true, reasonCode: "POLICY_CHANGE" });
  });

  it("belge metnini yalnızca JSON nesnesi olarak kabul eder", () => {
    expect(parseSettingDocument('{"a":1}')).toEqual({ a: 1 });
    expect(parseSettingDocument("[1]")).toBeNull();
    expect(parseSettingDocument("düz metin")).toBeNull();
    expect(parseSettingDocument("")).toBeNull();
  });
});
