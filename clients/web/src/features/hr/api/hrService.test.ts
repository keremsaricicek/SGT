import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createHrService } from "./hrService";

const ID = "22222222-2222-4222-8222-222222222222";

describe("HrService", () => {
  it("boş filtre değerlerini sorgudan çıkarır ve imleci iletir", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/hr/leaves", body: { items: [], nextCursor: "abc" } }]);
    const page = await createHrService(testApi(fake.fetch)).leaves("Pending", "", "cursor-1");
    const q = fake.requests[0]?.url.searchParams;
    expect(q?.get("status")).toBe("Pending");
    expect(q?.has("employeeId")).toBe(false);
    expect(q?.get("cursor")).toBe("cursor-1");
    expect(page.nextCursor).toBe("abc");
  });

  it("bordro onayı ve ödemesi ayrı uçlara gider (dört göz)", async () => {
    const fake = fakeFetch([
      { method: "POST", path: `/api/v1/hr/payroll/runs/${ID}/decision` },
      { method: "POST", path: `/api/v1/hr/payroll/runs/${ID}/pay` },
    ]);
    const svc = createHrService(testApi(fake.fetch));
    await svc.decidePayrollRun(ID, true, "PAYROLL_APPROVE");
    await svc.payPayrollRun(ID, "PAYROLL_PAY");
    expect(fake.requests[0]?.body).toEqual({ approve: true, reasonCode: "PAYROLL_APPROVE" });
    expect(fake.requests[1]?.body).toEqual({ reasonCode: "PAYROLL_PAY" });
  });
});
