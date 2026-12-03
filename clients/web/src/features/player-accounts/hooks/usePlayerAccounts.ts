"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import type { Schemas } from "@/shared/api/client";
import type { AccountTransaction, RejectedHand } from "../api/playerAccountsService";
import { createPlayerAccountsService } from "../api/playerAccountsService";

export function usePlayerAccount(playerId: string, token: number) {
  return useApiQuery(`player-accounts/${playerId}#${token}`, (api) => createPlayerAccountsService(api).account(playerId));
}

export function useAccountTransactions(playerId: string, kind: string, token: number) {
  return useCursorList<AccountTransaction>(`player-accounts/${playerId}/tx?${kind}#${token}`, (api, cursor) =>
    createPlayerAccountsService(api).transactions(playerId, { kind: kind || undefined, cursor }),
  );
}

export function useReconciliation(from: string | null, to: string | null, token: number) {
  return useApiQuery(`player-accounts/reconciliation?${from}&${to}#${token}`, (api) => createPlayerAccountsService(api).reconciliation({ from, to }));
}

export function useRejectedHands(status: string, token: number) {
  return useCursorList<RejectedHand>(`player-accounts/rejected?${status}#${token}`, (api, cursor) =>
    createPlayerAccountsService(api).rejectedHands({ status: status || undefined, cursor }),
  );
}

/** Hesap açılış ekranındaki oyuncu araması (en az 2 karakter). */
export function usePlayerFinder(term: string) {
  const q = term.trim();
  return useApiQuery(q.length >= 2 ? `player-accounts/find?${q}` : null, (api) =>
    api.data<Schemas["PlayerSummary"][]>(api.client.GET("/api/v1/players", { params: { query: { q } } })),
  );
}
