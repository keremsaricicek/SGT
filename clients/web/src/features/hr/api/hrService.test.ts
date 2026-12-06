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

  it("çalışan seçim araması arama metnini ve sınırı iletir, boş metni göndermez", async () => {
    const item = { id: ID, number: "E0001", firstName: "Deniz", lastName: "Örnek" };
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/hr/employees/lookup", body: { items: [item], nextCursor: null } }]);
    const svc = createHrService(testApi(fake.fetch));
    expect(await svc.lookupEmployees(" Den ", 20)).toEqual([item]);
    expect(fake.requests[0]?.url.searchParams.get("q")).toBe("Den");
    expect(fake.requests[0]?.url.searchParams.get("limit")).toBe("20");
    await svc.lookupEmployees("", 20);
    expect(fake.requests[1]?.url.searchParams.has("q")).toBe(false);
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

  it("fazla mesai talebi ve bahşiş havuzu doğru gövdeyle gider", async () => {
    const fake = fakeFetch([
      { method: "POST", path: "/api/v1/hr/overtime" },
      { method: "POST", path: "/api/v1/hr/tronc" },
    ]);
    const svc = createHrService(testApi(fake.fetch));
    await svc.requestOvertime({ requestId: ID, employeeId: ID, workDate: "2026-12-04", minutes: "90", reasonCode: "OT_REQUEST" });
    await svc.createTronc({
      requestId: ID,
      businessDate: "2026-12-04",
      currency: "TRY",
      total: "1500",
      participants: [{ employeeId: ID, weight: "2" }],
      reasonCode: "TRONC_CREATE",
    });
    expect(fake.requests[0]?.body).toMatchObject({ minutes: "90", reasonCode: "OT_REQUEST" });
    expect(fake.requests[1]?.body).toMatchObject({ total: "1500", participants: [{ employeeId: ID, weight: "2" }] });
  });

  it("personel sonlandırma ve aday aşama geçişi kendi uçlarına gider", async () => {
    const fake = fakeFetch([
      { method: "POST", path: `/api/v1/hr/employees/${ID}/terminate` },
      { method: "POST", path: `/api/v1/hr/recruitment/candidates/${ID}/stage` },
    ]);
    const svc = createHrService(testApi(fake.fetch));
    await svc.terminate(ID, "2026-12-31", "EMP_TERMINATE");
    await svc.moveCandidate(ID, "Interview", "CAND_STAGE");
    expect(fake.requests[0]?.body).toEqual({ date: "2026-12-31", reasonCode: "EMP_TERMINATE" });
    expect(fake.requests[1]?.body).toEqual({ stage: "Interview", reasonCode: "CAND_STAGE" });
  });
});
