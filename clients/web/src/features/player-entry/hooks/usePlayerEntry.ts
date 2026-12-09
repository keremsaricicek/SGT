"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import type { Schemas } from "@/shared/api/client";
import { createPlayerEntryService } from "../api/playerEntryService";

export function useEntrySettings(token: number) {
  return useApiQuery(`players/entry/settings#${token}`, (api) => createPlayerEntryService(api).settings());
}

export function useActiveRestrictions(type: string, token: number) {
  return useApiQuery(`players/restrictions?${type}#${token}`, (api) =>
    createPlayerEntryService(api).activeRestrictions((type || undefined) as Schemas["RestrictionType"] | undefined),
  );
}
