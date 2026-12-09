import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createPlayerCareService } from "./playerCareService";

const P = "66666666-6666-4666-8666-666666666666";
const H = "77777777-7777-4777-8777-777777777777";

describe("PlayerCareService", () => {
  it("host atar, kaldırır (null) ve portföyü okur", async () => {
    const fake = fakeFetch([
      { method: "PUT", path: `/api/v1/players/${P}/host` },
      { method: "GET", path: `/api/v1/players/hosts/${H}/players`, body: [] },
    ]);
    const svc = createPlayerCareService(testApi(fake.fetch));
    await svc.assignHost(P, H, "VIP");
    await svc.assignHost(P, null, "VIP_END");
    await svc.hostPlayers(H);
    expect(fake.requests[0]?.body).toEqual({ hostUserId: H, reasonCode: "VIP" });
    expect(fake.requests[1]?.body).toEqual({ hostUserId: null, reasonCode: "VIP_END" });
  });

  it("doğum günlerini listeler ve yayımlar", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/players/birthdays", body: [] },
      { method: "POST", path: "/api/v1/players/birthdays/publish", body: { date: "2026-12-04", published: 2, alreadyPublished: 0 } },
    ]);
    const svc = createPlayerCareService(testApi(fake.fetch));
    await svc.birthdays("2026-12-04", 7);
    await expect(svc.publishBirthdays("2026-12-04", "BDAY")).resolves.toMatchObject({ published: 2 });
    expect(fake.requests[0]?.url.searchParams.get("days")).toBe("7");
  });
});
