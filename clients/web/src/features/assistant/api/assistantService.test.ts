import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createAssistantService } from "./assistantService";

const SESSION = "22222222-2222-4222-8222-222222222222";
const PROPOSAL = "33333333-3333-4333-8333-333333333333";

describe("AssistantService", () => {
  it("sohbet isteğini gönderir ve öneriyi yanıtta taşır", async () => {
    const fake = fakeFetch([
      {
        method: "POST",
        path: "/api/v1/assistant/chat",
        body: { sessionId: SESSION, text: "Tamam", proposal: { id: PROPOSAL, kind: "Stay", summary: "Konaklama talebi", expiresAt: "2026-12-05T12:00:00Z" } },
      },
    ]);
    const reply = await createAssistantService(testApi(fake.fetch)).chat(null, "Oyuncu için oda ayır");
    expect(fake.requests[0]?.body).toEqual({ sessionId: null, message: "Oyuncu için oda ayır" });
    expect(reply.proposal?.id).toBe(PROPOSAL);
  });

  it("öneri onayı sonuç kimliğini döner", async () => {
    const fake = fakeFetch([{ method: "POST", path: `/api/v1/assistant/proposals/${PROPOSAL}/confirm`, body: { resultId: SESSION } }]);
    await expect(createAssistantService(testApi(fake.fetch)).confirm(PROPOSAL)).resolves.toBe(SESSION);
  });

  it("durak talepleri durum filtresiyle listelenir ve onay gövdesi gider", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/assistant/stay-requests", body: { items: [], nextCursor: null } },
      { method: "POST", path: `/api/v1/assistant/stay-requests/${PROPOSAL}/decision` },
    ]);
    const svc = createAssistantService(testApi(fake.fetch));
    await svc.stayRequests("Pending", null);
    await svc.decideStayRequest(PROPOSAL, false, "STAY_REJECT");
    expect(fake.requests[0]?.url.searchParams.get("status")).toBe("Pending");
    expect(fake.requests[1]?.body).toEqual({ approve: false, reasonCode: "STAY_REJECT" });
  });
});
