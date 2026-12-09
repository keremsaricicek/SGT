import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { barPercent, createReportsService, freshness } from "./reportsService";

const ID = "44444444-4444-4444-8444-444444444444";

describe("raporlar: yardımcılar", () => {
  it("tazelik: sunucu bayat, yenileme hatası ya da eski veri bayat sayılır", () => {
    expect(freshness({ isStale: false, ageSeconds: 3 }, false)).toBe("fresh");
    expect(freshness({ isStale: true, ageSeconds: 3 }, false)).toBe("stale");
    expect(freshness({ isStale: false, ageSeconds: 3 }, true)).toBe("stale");
    expect(freshness({ isStale: false, ageSeconds: "120" }, false)).toBe("stale");
    expect(freshness(undefined, false)).toBe("fresh");
  });

  it("ilerleme çubuğu 0–100 arasına sıkışır", () => {
    expect(barPercent(250)).toBe(100);
    expect(barPercent(-4)).toBe(0);
    expect(barPercent("42.5")).toBe(42.5);
    expect(barPercent("x")).toBe(0);
  });
});

describe("ReportsService", () => {
  it("canlı salonu sayfa parametreleriyle okur", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/reports/live-floor", body: { floorAvailable: true } }]);
    await createReportsService(testApi(fake.fetch)).liveFloor(2, 12);
    expect(fake.requests[0]?.url.searchParams.get("page")).toBe("2");
    expect(fake.requests[0]?.url.searchParams.get("pageSize")).toBe("12");
  });

  it("yönetici panelini tarihle okur, hedef önerir ve karar verir", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/reports/management-panel", body: { rows: [] } },
      { method: "POST", path: "/api/v1/reports/targets/proposals", status: 201, body: { id: ID } },
      { method: "GET", path: "/api/v1/reports/targets/proposals", body: { items: [], nextCursor: null } },
      { method: "POST", path: `/api/v1/reports/targets/proposals/${ID}/decision` },
    ]);
    const svc = createReportsService(testApi(fake.fetch));
    await svc.managementPanel("2026-12-03");
    await svc.proposeTarget({ requestId: ID, period: "Daily", kind: "WinTarget", currency: "TRY", amount: "1000", note: null, reasonCode: "WEEKLY_PLAN" });
    await expect(svc.targetProposals({ status: "Pending", cursor: null })).resolves.toEqual({ items: [], nextCursor: null });
    await svc.decideTarget(ID, true, "OK");
    expect(fake.requests[0]?.url.searchParams.get("date")).toBe("2026-12-03");
    expect(fake.requests[2]?.url.searchParams.get("status")).toBe("Pending");
    expect(fake.requests[3]?.body).toEqual({ approve: true, reasonCode: "OK" });
  });
});
