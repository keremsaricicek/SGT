import type { Schemas, SgtApi } from "@/shared/api/client";

export type PeriodReopening = Schemas["ReopeningView"];
export const REOPEN_STATUSES = ["Pending", "Approved", "Rejected"] as const;

/**
 * Dönem yeniden açma (dört göz) ve varsayılan eşleme önerisi/onayı çağrıları.
 * Uçlar: /accounting/period-reopenings*, /accounting/periods/{y}/{m}/reopen-requests, /accounting/mappings/(propose|approve)-defaults.
 */
export function createGovernanceService(api: SgtApi) {
  const { client } = api;
  return {
    reopenings: (status: string, cursor: string | null) =>
      api.data<Schemas["ReopeningPage"]>(
        client.GET("/api/v1/accounting/period-reopenings", { params: { query: { ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: 50 } } }),
      ),
    requestReopen: (year: number, month: number, requestId: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/accounting/periods/{year}/{month}/reopen-requests", { params: { path: { year, month } }, body: { requestId, reasonCode } })),
    decideReopen: (requestId: string, approve: boolean, reasonCode: string) =>
      api.done(client.POST("/api/v1/accounting/period-reopenings/{requestId}/decision", { params: { path: { requestId } }, body: { approve, reasonCode } })),
    proposeDefaults: (reasonCode: string) => api.data<Schemas["DefaultMappingsResult"]>(client.POST("/api/v1/accounting/mappings/propose-defaults", { body: { reasonCode } })),
    approveDefaults: (reasonCode: string) => api.data<Schemas["ApproveDefaultsResult"]>(client.POST("/api/v1/accounting/mappings/approve-defaults", { body: { reasonCode } })),
  };
}
