"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import type { PlayerHistoryEntry } from "../api/types";
import { createPlayerHistoryService } from "../api/playerHistoryService";

export function usePlayerHistory(playerId: string, from: string, to: string) {
  return useCursorList<PlayerHistoryEntry>(`players/${playerId}/history?${from}&${to}`, (api, cursor) =>
    createPlayerHistoryService(api).history(playerId, { from, to, cursor }),
  );
}

export function usePlayerDocuments(playerId: string, token: number) {
  return useApiQuery(`players/${playerId}/documents#${token}`, (api) => createPlayerHistoryService(api).documents(playerId));
}

export function useRestrictionHistory(playerId: string) {
  return useApiQuery(`players/${playerId}/restriction-history`, (api) => createPlayerHistoryService(api).restrictionHistory(playerId));
}
