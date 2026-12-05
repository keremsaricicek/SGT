"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { createPlayerCareService } from "../api/playerCareService";

export function useHostPlayers(hostUserId: string, token: number) {
  return useApiQuery(hostUserId ? `players/hosts/${hostUserId}#${token}` : null, (api) => createPlayerCareService(api).hostPlayers(hostUserId));
}

export function useBirthdays(from: string, days: number, token: number) {
  return useApiQuery(from ? `players/birthdays?${from}&${days}#${token}` : null, (api) => createPlayerCareService(api).birthdays(from, days));
}
