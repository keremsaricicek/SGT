"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { createPreferencesService } from "../api/preferencesService";

export function usePreferences(playerId: string, token: number) {
  return useApiQuery(`players/${playerId}/preferences#${token}`, (api) => createPreferencesService(api).get(playerId));
}
