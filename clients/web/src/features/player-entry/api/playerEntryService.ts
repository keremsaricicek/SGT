import type { Schemas, SgtApi } from "@/shared/api/client";

export type EntryResult = Schemas["EntryResult"];
export type EntryCheckInput = Schemas["CheckEntryRequest"];
export type EntrySettings = Schemas["EntrySettingsView"];
export type ActiveRestriction = Schemas["ActiveRestrictionView"];
export const RESTRICTION_FILTERS = ["Banned", "SelfExcluded", "Blacklisted"] as const;

/** Giriş kontrolü (Spec 023) ve aktif kısıtlama listesi (Spec 024). */
export interface PlayerEntryService {
  check(input: EntryCheckInput): Promise<EntryResult>;
  settings(): Promise<EntrySettings>;
  setMinimumAge(minimumAge: number, reasonCode: string): Promise<void>;
  activeRestrictions(type?: Schemas["RestrictionType"]): Promise<ActiveRestriction[]>;
}

export function createPlayerEntryService(api: SgtApi): PlayerEntryService {
  const { client } = api;
  return {
    check: (body) => api.data<EntryResult>(client.POST("/api/v1/players/entry/check", { body })),
    settings: () => api.data<EntrySettings>(client.GET("/api/v1/players/entry/settings")),
    setMinimumAge: (minimumAge, reasonCode) => api.done(client.PUT("/api/v1/players/entry/settings", { body: { minimumAge, reasonCode } })),
    activeRestrictions: (type) =>
      api.data<ActiveRestriction[]>(client.GET("/api/v1/players/restrictions", { params: { query: type ? { type } : {} } })),
  };
}
