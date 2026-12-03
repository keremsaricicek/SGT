import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createPlayerHistoryService, fileToBase64 } from "./playerHistoryService";

const PID = "11111111-1111-4111-8111-111111111111";
const DOC = "22222222-2222-4222-8222-222222222222";

describe("PlayerHistoryService", () => {
  it("geçmişi aralık ve imleçle okur", async () => {
    const fake = fakeFetch([{ method: "GET", path: `/api/v1/players/${PID}/history`, body: { items: [], nextCursor: null } }]);
    await createPlayerHistoryService(testApi(fake.fetch)).history(PID, { from: "2026-11-01T00:00:00.000Z", to: "2026-12-01T00:00:00.000Z", cursor: "c" });
    const q = fake.requests[0]?.url.searchParams;
    expect(q?.get("from")).toBe("2026-11-01T00:00:00.000Z");
    expect(q?.get("cursor")).toBe("c");
  });

  it("belgeleri listeler, yükler ve arşivler", async () => {
    const fake = fakeFetch([
      { method: "GET", path: `/api/v1/players/${PID}/documents`, body: [] },
      { method: "POST", path: `/api/v1/players/${PID}/documents`, status: 201, body: { id: DOC } },
      { method: "POST", path: `/api/v1/players/${PID}/documents/${DOC}/archive` },
    ]);
    const svc = createPlayerHistoryService(testApi(fake.fetch));
    await svc.documents(PID);
    await svc.upload(PID, { kind: "Identity", fileName: "kimlik.png", contentType: "image/png", contentBase64: "AAAA", reasonCode: "KYC" });
    await svc.archive(PID, DOC, "EXPIRED");
    expect(fake.requests[1]?.body).toMatchObject({ kind: "Identity", contentBase64: "AAAA" });
    expect(fake.requests[2]?.body).toEqual({ reasonCode: "EXPIRED" });
  });

  it("belge içeriğini gerekçe koduyla indirir", async () => {
    const fake = fakeFetch([]);
    const fetch = async (request: Request) => {
      fake.requests.push({ method: request.method, url: new URL(request.url), headers: request.headers, body: undefined });
      return new Response("içerik", { status: 200, headers: { "Content-Type": "application/pdf" } });
    };
    const blob = await createPlayerHistoryService(testApi(fetch)).download(PID, DOC, "AUDIT");
    expect(await blob.text()).toBe("içerik");
    expect(fake.requests[0]?.url.searchParams.get("reasonCode")).toBe("AUDIT");
  });

  it("kısıtlama geçmişini okur", async () => {
    const fake = fakeFetch([{ method: "GET", path: `/api/v1/players/${PID}/restrictions`, body: [] }]);
    await expect(createPlayerHistoryService(testApi(fake.fetch)).restrictionHistory(PID)).resolves.toEqual([]);
  });

  it("dosyayı base64'e çevirir", async () => {
    const file = new File(["abc"], "a.txt", { type: "text/plain" });
    await expect(fileToBase64(file)).resolves.toBe("YWJj");
  });
});
