import type { Schemas, SgtApi } from "@/shared/api/client";

export type AssistantReply = Schemas["AssistantReply"];
export type SessionSummary = Schemas["SessionSummary"];
export type SessionView = Schemas["SessionView"];
export type ChatMessage = Schemas["ChatMessage"];
export type ProposalOffer = Schemas["ProposalOffer"];

/** Asistan (S Assistant): sohbet, öneri onayı/iptali, oturum geçmişi ve geçmişi temizleme. */
export interface AssistantService {
  chat(sessionId: string | null, message: string): Promise<AssistantReply>;
  sessions(): Promise<SessionSummary[]>;
  session(sessionId: string): Promise<SessionView>;
  deleteSession(sessionId: string): Promise<void>;
  confirm(proposalId: string): Promise<string>;
  cancel(proposalId: string): Promise<void>;
  purgeHistory(): Promise<void>;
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
  };
}
