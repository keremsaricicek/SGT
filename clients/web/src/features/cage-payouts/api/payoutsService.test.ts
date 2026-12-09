import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createPayoutsService } from "./payoutsService";

const ID = "22222222-2222-4222-8222-222222222222";

describe("PayoutsService", () => {
  it("personel ödemesini banka yöntemiyle vardiyasız uygular", async () => {
    const fake = fakeFetch([{ method: "POST", path: `/api/v1/staff-payouts/${ID}/apply` }]);
    await createPayoutsService(testApi(fake.fetch)).applyStaffPayout(ID, "Bank", null, "PAID");
    expect(fake.requests[0]?.body).toEqual({ method: "Bank", shiftId: null, reasonCode: "PAID" });
  });

  it("otel tahsilatını açık vardiyaya uygular", async () => {
    const fake = fakeFetch([{ method: "POST", path: `/api/v1/hotel-cash/${ID}/apply` }]);
    await createPayoutsService(testApi(fake.fetch)).applyHotelCash(ID, ID, "SHIFT_OPENED");
    expect(fake.requests[0]?.body).toEqual({ shiftId: ID, reasonCode: "SHIFT_OPENED" });
  });
});
