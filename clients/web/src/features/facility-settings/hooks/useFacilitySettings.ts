"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import type { SettingProposal } from "../api/facilitySettingsService";
import { createFacilitySettingsService } from "../api/facilitySettingsService";

export function useCurrentSettings() {
  return useApiQuery("settings/finance", (api) => createFacilitySettingsService(api).current());
}

export function useSettingProposals(status: string, refreshToken: number) {
  return useCursorList<SettingProposal>(`settings/finance/proposals?${status}#${refreshToken}`, (api, cursor) =>
    createFacilitySettingsService(api).proposals({ status: status || undefined, cursor }),
  );
}
