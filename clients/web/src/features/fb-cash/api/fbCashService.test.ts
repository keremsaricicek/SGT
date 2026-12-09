import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createFbCashService } from "./fbCashService";

const ID = "22222222-2222-4222-8222-222222222222";

describe("FbCashService", () => {
  it("tahsilatları durum ve imleçle listeler, vardiyaya uygular", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/fb-cash", body: { items: [], nextCursor: null } },
      { method: "POST", path: `/api/v1/fb-cash/${ID}/apply` },
    ]);
    const svc = createFbCashService(testApi(fake.fetch));
    await svc.list({ status: "Pending", cursor: "c2" });
    await svc.apply(ID, ID, "SHIFT_OPENED");
    expect(fake.requests[0]?.url.searchParams.get("status")).toBe("Pending");
    expect(fake.requests[0]?.url.searchParams.get("cursor")).toBe("c2");
    expect(fake.requests[1]?.body).toEqual({ shiftId: ID, reasonCode: "SHIFT_OPENED" });
  });
});
