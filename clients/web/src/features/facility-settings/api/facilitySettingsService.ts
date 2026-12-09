import type { Schemas, SgtApi } from "@/shared/api/client";

export type FacilitySettings = Schemas["FacilitySettings"];
export type SettingView = Schemas["SettingView"];
export type SettingProposal = Schemas["SettingProposalView"];
export type SettingProposalPage = Schemas["SettingProposalPage"];
export type SettingProposalInput = Schemas["SettingProposalRequest"];

export const PROPOSAL_STATUSES = ["Pending", "Approved", "Rejected"] as const;

/** Belge metnini JSON nesnesi olarak çözer; nesne değilse ya da bozuksa null. */
export function parseSettingDocument(text: string): Record<string, unknown> | null {
  try {
    const value: unknown = JSON.parse(text);
    return typeof value === "object" && value !== null && !Array.isArray(value) ? (value as Record<string, unknown>) : null;
  } catch {
    return null;
  }
}

/** Tesis ayarları (öner/onayla): değişiklik dört gözlü; onaylanınca yeni sürüm geçerli olur. */
export interface FacilitySettingsService {
  current(): Promise<FacilitySettings>;
  proposals(filter: { status?: string; cursor?: string | null }): Promise<SettingProposalPage>;
  propose(input: SettingProposalInput): Promise<void>;
  decide(proposalId: string, approve: boolean, reasonCode: string): Promise<void>;
}

export function createFacilitySettingsService(api: SgtApi): FacilitySettingsService {
  const { client } = api;
  return {
    current: () => api.data<FacilitySettings>(client.GET("/api/v1/settings/finance")),
    proposals: ({ status, cursor }) =>
      api.data<SettingProposalPage>(
        client.GET("/api/v1/settings/finance/proposals", {
          params: { query: { ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: 50 } },
        }),
      ),
    propose: (body) => api.done(client.POST("/api/v1/settings/finance/proposals", { body })),
    decide: (proposalId, approve, reasonCode) =>
      api.done(
        client.POST("/api/v1/settings/finance/proposals/{proposalId}/decision", {
          params: { path: { proposalId } },
          body: { approve, reasonCode },
        }),
      ),
  };
}
