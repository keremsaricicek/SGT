import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createPlayerEntryService } from "./playerEntryService";

describe("PlayerEntryService", () => {
  it("giriş kontrolünü kart numarasıyla gönderir ve sonucu döner", async () => {
    const result = { decision: "Denied", denyReason: "Banned", warnings: [], playerId: null, playerNumber: "P000009", firstName: null, lastName: null };
    const fake = fakeFetch([{ method: "POST", path: "/api/v1/players/entry/check", body: result }]);
    const out = await createPlayerEntryService(testApi(fake.fetch)).check({ cardNumber: "C-1", readFromDevice: false, reasonCode: "DOOR_CHECK" });
    expect(out.decision).toBe("Denied");
    expect(fake.requests[0]?.body).toEqual({ cardNumber: "C-1", readFromDevice: false, reasonCode: "DOOR_CHECK" });
  });

  it("alt yaş sınırını okur ve değiştirir", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/players/entry/settings", body: { minimumAge: 18 } },
      { method: "PUT", path: "/api/v1/players/entry/settings" },
    ]);
    const svc = createPlayerEntryService(testApi(fake.fetch));
    await expect(svc.settings()).resolves.toEqual({ minimumAge: 18 });
    await svc.setMinimumAge(21, "POLICY");
    expect(fake.requests[1]?.body).toEqual({ minimumAge: 21, reasonCode: "POLICY" });
  });

  it("aktif kısıtlamaları türe göre listeler", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/players/restrictions", body: [] }]);
    await createPlayerEntryService(testApi(fake.fetch)).activeRestrictions("Banned");
    expect(fake.requests[0]?.url.searchParams.get("type")).toBe("Banned");
  });
});
