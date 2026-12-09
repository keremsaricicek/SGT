import type { Schemas, SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";

export type IncidentSummary = Schemas["IncidentSummaryView"];
export type IncidentReport = Schemas["IncidentReportView"];
export type IncidentNote = Schemas["IncidentNoteView"];
export type IncidentTimeline = Schemas["IncidentTimelineView"];
export type OpenIncidentInput = Schemas["AuditOpenIncidentRequest"];

/** Sunucu sözleşmesindeki kod kümeleri (Audit domain enum'ları). */
export const INCIDENT_CATEGORIES = ["Cheating", "Theft", "Dispute", "Safety", "Procedure", "Other"] as const;
export const INCIDENT_SEVERITIES = ["Low", "Medium", "High"] as const;
export const INCIDENT_STATUSES = ["Open", "ClosePending", "Closed"] as const;
export const INCIDENT_PAGE_SIZE = 50;

export interface IncidentFilter {
  readonly status: string;
  readonly category: string;
}

/**
 * Gözetim olayları (surveillance.incidents): açma, liste, rapor, kanıt notu, kapatma talebi ve dört göz kararı.
 * Sunucu uçları: /audit/incidents*. Olay kapanınca değişmez; sunucu bunu ayrıca reddeder.
 */
export function createSurveillanceService(api: SgtApi) {
  const { client } = api;
  return {
    list: (filter: IncidentFilter, cursor: string | null) =>
      api.data<CursorPage<IncidentSummary>>(
        client.GET("/api/v1/audit/incidents", {
          params: {
            query: {
              limit: INCIDENT_PAGE_SIZE,
              ...(filter.status ? { status: filter.status } : {}),
              ...(filter.category ? { category: filter.category } : {}),
              ...(cursor ? { cursor } : {}),
            },
          },
        }),
      ),
    report: (id: string) => api.data<IncidentReport>(client.GET("/api/v1/audit/incidents/{id}/report", { params: { path: { id } } })),
    open: (body: OpenIncidentInput) => api.done(client.POST("/api/v1/audit/incidents", { body })),
    addNote: (id: string, noteId: string, text: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/audit/incidents/{id}/notes", { params: { path: { id } }, body: { noteId, text, reasonCode } })),
    requestClose: (id: string, resolution: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/audit/incidents/{id}/close-requests", { params: { path: { id } }, body: { resolution, reasonCode } })),
    decideClose: (id: string, approve: boolean, reasonCode: string) =>
      api.done(client.POST("/api/v1/audit/incidents/{id}/close-decision", { params: { path: { id } }, body: { approve, reasonCode } })),
  };
}

export type SurveillanceService = ReturnType<typeof createSurveillanceService>;

/** Kapatma talebi bekliyorsa ve talebi isteyen kişi değilse karar verilebilir (dört göz). */
export function canDecideClose(report: Pick<IncidentReport, "status" | "closeRequestedBy">, me: string | null): boolean {
  return report.status === "ClosePending" && me !== null && report.closeRequestedBy !== me;
}
