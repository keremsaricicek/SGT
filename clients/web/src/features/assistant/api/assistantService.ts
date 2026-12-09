import type { Schemas, SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";

export type AssistantReply = Schemas["AssistantReply"];
export type SessionSummary = Schemas["SessionSummary"];
export type SessionView = Schemas["SessionView"];
export type ChatMessage = Schemas["ChatMessage"];
export type ProposalOffer = Schemas["ProposalOffer"];
export type StayRequestView = Schemas["StayRequestView"];
export type WorkItemView = Schemas["WorkItemView"];

const PAGE_SIZE = 50;

/** Asistan (S Assistant): sohbet, öneri onayı/iptali, oturum geçmişi ve geçmişi temizleme. */
export interface AssistantService {
  chat(sessionId: string | null, message: string): Promise<AssistantReply>;
  sessions(): Promise<SessionSummary[]>;
  session(sessionId: string): Promise<SessionView>;
  deleteSession(sessionId: string): Promise<void>;
  confirm(proposalId: string): Promise<string>;
  cancel(proposalId: string): Promise<void>;
  purgeHistory(): Promise<void>;
  stayRequests(status: string, cursor: string | null): Promise<CursorPage<StayRequestView>>;
  createStayRequest(body: Schemas["StayRequestBody"]): Promise<void>;
  decideStayRequest(stayRequestId: string, approve: boolean, reasonCode: string): Promise<void>;
  workItems(status: string, cursor: string | null): Promise<CursorPage<WorkItemView>>;
  completeWorkItem(workItemId: string): Promise<void>;
}

export function createAssistantService(api: SgtApi): AssistantService {
  const { client } = api;
  return {
    chat: (sessionId, message) => api.data<AssistantReply>(client.POST("/api/v1/assistant/chat", { body: { sessionId, message } })),
    sessions: () => api.data<SessionSummary[]>(client.GET("/api/v1/assistant/sessions", { params: { query: { limit: 50 } } })),
    session: (sessionId) => api.data<SessionView>(client.GET("/api/v1/assistant/sessions/{sessionId}", { params: { path: { sessionId } } })),
    deleteSession: (sessionId) => api.done(client.DELETE("/api/v1/assistant/sessions/{sessionId}", { params: { path: { sessionId } } })),
    async confirm(proposalId) {
      const result = await api.data<Schemas["ConfirmResponse"]>(
        client.POST("/api/v1/assistant/proposals/{proposalId}/confirm", { params: { path: { proposalId } } }),
      );
      return result.resultId;
    },
    cancel: (proposalId) => api.done(client.POST("/api/v1/assistant/proposals/{proposalId}/cancel", { params: { path: { proposalId } } })),
    purgeHistory: () => api.done(client.POST("/api/v1/assistant/history/purge")),
    async stayRequests(status, cursor) {
      // Sorgu parametreleri boşsa çıkarılır; openapi-fetch sorgu tipi koşullu alanlarla birleşmediği için `as never` (bkz. hrService).
      const query: Record<string, string | number> = { limit: PAGE_SIZE };
      if (status) query.status = status;
      if (cursor) query.cursor = cursor;
      const r = await api.data<{ items: StayRequestView[]; nextCursor: string | null }>(
        client.GET("/api/v1/assistant/stay-requests", { params: { query: query as never } }),
      );
      return { items: r.items, nextCursor: r.nextCursor };
    },
    createStayRequest: (body) => api.done(client.POST("/api/v1/assistant/stay-requests", { body })),
    decideStayRequest: (stayRequestId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/assistant/stay-requests/{stayRequestId}/decision", { params: { path: { stayRequestId } }, body: { approve, reasonCode } })),
    async workItems(status, cursor) {
      const query: Record<string, string | number> = { limit: PAGE_SIZE };
      if (status) query.status = status;
      if (cursor) query.cursor = cursor;
      const r = await api.data<{ items: WorkItemView[]; nextCursor: string | null }>(
        client.GET("/api/v1/assistant/work-items", { params: { query: query as never } }),
      );
      return { items: r.items, nextCursor: r.nextCursor };
    },
    completeWorkItem: (workItemId) =>
      api.done(client.POST("/api/v1/assistant/work-items/{workItemId}/complete", { params: { path: { workItemId } } })),
  };
}
