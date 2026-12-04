"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import type { TargetProposal } from "../api/reportsService";
import { createReportsService } from "../api/reportsService";

/** `tick` her yenilemede artar; sorgu anahtarına eklenir, önceki veri yeni yanıt gelene dek ekranda kalır. */
export function useLiveFloor(page: number, pageSize: number, tick: number) {
  return useApiQuery(`reports/live-floor?${page}&${pageSize}#${tick}`, (api) => createReportsService(api).liveFloor(page, pageSize));
}

export function useManagementPanel(date: string, token: number) {
  return useApiQuery(`reports/management-panel?${date}#${token}`, (api) => createReportsService(api).managementPanel(date || undefined));
}

export function useTargetProposals(status: string, token: number) {
  return useCursorList<TargetProposal>(`reports/targets?${status}#${token}`, (api, cursor) =>
    createReportsService(api).targetProposals({ status: status || undefined, cursor }),
  );
}
