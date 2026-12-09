import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createVaultService, decisionGroup, decisionScreen } from "./vaultService";

const ID = "11111111-1111-4111-8111-111111111111";
const LINES = [{ instrument: "Cash" as const, currency: "TRY", amount: "1000.50" }];

describe("VaultService", () => {
  it("stok, tutarlılık ve işlem listesini okur; filtreleri sorguya yazar", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/vault/stock", body: { balances: [] } },
      { method: "GET", path: "/api/v1/vault/consistency", body: { consistent: true, checkedAt: "2026-12-03T10:00:00Z", lines: [] } },
      { method: "GET", path: "/api/v1/vault/operations", body: { items: [], nextCursor: null } },
    ]);
    const vault = createVaultService(testApi(fake.fetch));
    await vault.stock();
    await expect(vault.consistency()).resolves.toMatchObject({ consistent: true });
    await vault.operations({ status: "Pending", kinds: undefined, cursor: "c1" });
    const query = fake.requests[2]?.url.searchParams;
    expect(query?.get("status")).toBe("Pending");
    expect(query?.get("cursor")).toBe("c1");
    expect(query?.get("kind")).toBeNull();
  });

  it("dış giriş/çıkış ve sayım isteklerini doğru uca gönderir", async () => {
    const fake = fakeFetch([
      { method: "POST", path: "/api/v1/vault/external-in", status: 201, body: { id: ID } },
      { method: "POST", path: "/api/v1/vault/external-out", status: 201, body: { id: ID } },
      { method: "POST", path: "/api/v1/vault/counts", status: 201, body: { id: ID } },
    ]);
    const vault = createVaultService(testApi(fake.fetch));
    const body = { requestId: ID, lines: LINES, note: "Test", reasonCode: "CASH_DEPOSIT" };
    await vault.requestExternal("ExternalIn", body);
    await vault.requestExternal("ExternalOut", body);
    await vault.requestExternal("Count", body);
    expect(fake.requests.map((r) => r.url.pathname)).toEqual(["/api/v1/vault/external-in", "/api/v1/vault/external-out", "/api/v1/vault/counts"]);
    expect(fake.requests[0]?.body).toEqual(body);
  });

  it("çekmeceye verme ve iade isteklerini vardiya ile gönderir", async () => {
    const fake = fakeFetch([
      { method: "POST", path: "/api/v1/vault/transfers/issues", status: 201, body: { id: ID } },
      { method: "POST", path: "/api/v1/vault/transfers/returns", status: 201, body: { id: ID } },
    ]);
    const vault = createVaultService(testApi(fake.fetch));
    const body = { requestId: ID, shiftId: ID, lines: LINES, note: null, reasonCode: "SHIFT_REFILL" };
    await vault.requestTransfer("DrawerIssue", body);
    await vault.requestTransfer("DrawerReturn", body);
    expect(fake.requests.map((r) => r.url.pathname)).toEqual(["/api/v1/vault/transfers/issues", "/api/v1/vault/transfers/returns"]);
  });

  it("karar ucunu işlem türüne göre seçer", async () => {
    expect(decisionGroup("ExternalIn")).toBe("external");
    expect(decisionGroup("DrawerReturn")).toBe("transfers");
    expect(decisionGroup("Count")).toBe("counts");
    expect(decisionScreen("DrawerIssue")).toBe("vault.transfer");
    const fake = fakeFetch([{ method: "POST", path: `/api/v1/vault/transfers/${ID}/decision` }]);
    await createVaultService(testApi(fake.fetch)).decide("DrawerIssue", ID, false, "WRONG_AMOUNT");
    expect(fake.requests[0]?.body).toEqual({ approve: false, reasonCode: "WRONG_AMOUNT" });
  });

  it("açık vardiya özetini okur", async () => {
    const fake = fakeFetch([{ method: "GET", path: `/api/v1/cage/shifts/${ID}`, body: { shiftId: ID, balances: [], transactions: [], closingCounts: [] } }]);
    await expect(createVaultService(testApi(fake.fetch)).shift(ID)).resolves.toMatchObject({ shiftId: ID });
  });
});
