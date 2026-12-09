import type { Schemas, SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";

export type OfficialSettings = Schemas["OfficialSettingsView"];
export type OfficialProposal = Schemas["OfficialSettingsProposalView"];
export type OfficialProposalInput = Schemas["OfficialSettingsProposalRequest"];

/** Eşik tanımlanabilen para birimleri (sunucu sözleşmesi). */
export const OFFICIAL_CURRENCIES = ["TRY", "EUR", "GBP", "USD"] as const;
export const OFFICIAL_PAGE_SIZE = 50;

/**
 * Resmi rapor ayarları (report.official_settings): yürürlükteki ayar, öneriler ve dört göz kararı.
 * Sunucu uçları: /reports/official-settings*. Eşik değeri boş (null) gönderilirse o para birimi için eşik yoktur.
 */
export function createOfficialSettingsService(api: SgtApi) {
  const { client } = api;
  return {
    current: () => api.data<OfficialSettings>(client.GET("/api/v1/reports/official-settings")),
    proposals: (cursor: string | null) =>
      api.data<CursorPage<OfficialProposal>>(
        client.GET("/api/v1/reports/official-settings/proposals", {
          params: { query: { limit: OFFICIAL_PAGE_SIZE, ...(cursor ? { cursor } : {}) } },
        }),
      ),
    propose: (body: OfficialProposalInput) => api.done(client.POST("/api/v1/reports/official-settings/proposals", { body })),
    decide: (proposalId: string, approve: boolean, reasonCode: string) =>
      api.done(
        client.POST("/api/v1/reports/official-settings/proposals/{proposalId}/decision", {
          params: { path: { proposalId } },
          body: { approve, reasonCode },
        }),
      ),
  };
}

/** Yüzde: 0–100 arası, en çok iki ondalıklı. Geçersizse null. */
export function parseTaxPercent(value: string): string | null {
  const normalized = value.trim().replace(",", ".");
  if (!normalized) return null;
  if (!/^\d{1,3}(\.\d{1,2})?$/.test(normalized) || Number(normalized) > 100) return null;
  return normalized;
}

/** Tutar alanı: boşsa "eşik yok" (null); doluysa pozitif, en çok iki ondalıklı olmalı. Geçersizse undefined. */
export function parseThreshold(value: string): string | null | undefined {
  const normalized = value.trim().replace(",", ".");
  if (!normalized) return null;
  return /^\d+(\.\d{1,2})?$/.test(normalized) && Number(normalized) > 0 ? normalized : undefined;
}
