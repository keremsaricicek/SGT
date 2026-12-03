"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import type { DirectComp } from "../api/loyaltyService";
import { createLoyaltyService } from "../api/loyaltyService";

export function useDirectComps(status: string, token: number) {
  return useCursorList<DirectComp>(`loyalty/direct-comps?${status}#${token}`, (api, cursor) =>
    createLoyaltyService(api).directComps({ status: status || undefined, cursor }),
  );
}

export function useCompPolicy(token: number) {
  return useApiQuery(`loyalty/comp-policy#${token}`, (api) => createLoyaltyService(api).policy());
}

export function useLoyaltyRules(token: number) {
  return useApiQuery(`loyalty/rules#${token}`, (api) => createLoyaltyService(api).rules());
}
