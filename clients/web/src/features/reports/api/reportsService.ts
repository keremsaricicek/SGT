import type { Schemas, SgtApi } from "@/shared/api/client";

export type LiveFloor = Schemas["LiveFloorView"];
export type LiveTable = Schemas["LiveTableState"];
export type ManagementPanel = Schemas["ManagementPanel"];
export type PanelRow = Schemas["PanelRow"];
export type PanelAlert = Schemas["PanelAlert"];
export type TargetProposal = Schemas["TargetProposalView"];
export type TargetProposalInput = Schemas["TargetProposalRequest"];

export const TARGET_PERIODS = ["Daily", "Weekly"] as const;
export const TARGET_KINDS = ["WinTarget", "LossBudget"] as const;
export const TARGET_STATUSES = ["Pending", "Approved", "Rejected"] as const;
export const LIVE_TABLE_PAGE_SIZE = 12;
const PROPOSAL_PAGE_SIZE = 50;

/** Veri bu kadar saniyeden eskiyse (sunucu bayat demese de) ekran uyarı gösterir. */
export const CLIENT_STALE_SECONDS = 45;

export type Freshness = "fresh" | "stale";

/**
 * Canlı veri tazeliği: sunucu bayat diyorsa, son yenileme hata verdiyse ya da son başarılı okuma çok eskiyse bayat.
 * Bayat veri gizlenmez; "güncelleme zamanı" ile birlikte uyarıyla gösterilir.
 */
export function freshness(view: { isStale?: boolean; ageSeconds?: number | string } | undefined, refreshFailed: boolean): Freshness {
  if (!view) return "fresh";
  if (view.isStale || refreshFailed) return "stale";
  return Number(view.ageSeconds ?? 0) > CLIENT_STALE_SECONDS ? "stale" : "fresh";
}

/** İlerleme çubuğu genişliği (%): 0–100 arasına sıkıştırılır; sayı değilse 0. Yalnızca görsel; hesap sunucudadır. */
export function barPercent(percent: number | string): number {
  const value = Number(percent);
  if (!Number.isFinite(value)) return 0;
  return Math.min(100, Math.max(0, value));
}

export interface TargetPageView {
  readonly items: readonly TargetProposal[];
  readonly nextCursor: string | null;
}

/** Canlı salon panosu, yönetici paneli ve hedef önerileri (Spec 030). Hedef değişikliği öner/onayla (dört göz). */
export interface ReportsService {
  liveFloor(page: number, pageSize: number): Promise<LiveFloor>;
  managementPanel(date?: string): Promise<ManagementPanel>;
  targetProposals(filter: { status?: string; cursor: string | null }): Promise<TargetPageView>;
  proposeTarget(body: TargetProposalInput): Promise<void>;
  decideTarget(proposalId: string, approve: boolean, reasonCode: string): Promise<void>;
}

export function createReportsService(api: SgtApi): ReportsService {
  const { client } = api;
  return {
    liveFloor: (page, pageSize) => api.data<LiveFloor>(client.GET("/api/v1/reports/live-floor", { params: { query: { page, pageSize } } })),
    managementPanel: (date) =>
      api.data<ManagementPanel>(client.GET("/api/v1/reports/management-panel", { params: { query: date ? { date } : {} } })),
    async targetProposals({ status, cursor }) {
      const page = await api.data<Schemas["TargetProposalPage"]>(
        client.GET("/api/v1/reports/targets/proposals", {
          params: { query: { ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: PROPOSAL_PAGE_SIZE } },
        }),
      );
      return { items: page.items, nextCursor: page.nextCursor ?? null };
    },
    proposeTarget: (body) => api.done(client.POST("/api/v1/reports/targets/proposals", { body })),
    decideTarget: (proposalId, approve, reasonCode) =>
      api.done(
        client.POST("/api/v1/reports/targets/proposals/{proposalId}/decision", { params: { path: { proposalId } }, body: { approve, reasonCode } }),
      ),
  };
}
