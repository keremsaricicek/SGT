import type { Schemas, SgtApi } from "@/shared/api/client";

export type Preferences = Schemas["PreferencesView"];
export type PreferencesInput = Schemas["UpdatePreferencesRequest"];
export const SMOKING_OPTIONS = ["NoPreference", "Smoker", "NonSmoker"] as const;

/** Boş metni null yapar; API'ye boş dize gitmez. */
export function emptyToNull(value: string): string | null {
  const trimmed = value.trim();
  return trimmed === "" ? null : trimmed;
}

/** Oyuncu tercih kartı (Spec 005): okuma ve gerekçeli güncelleme. */
export interface PreferencesService {
  get(playerId: string): Promise<Preferences>;
  update(playerId: string, body: PreferencesInput): Promise<void>;
}

export function createPreferencesService(api: SgtApi): PreferencesService {
  const { client } = api;
  return {
    get: (playerId) => api.data<Preferences>(client.GET("/api/v1/players/{playerId}/preferences", { params: { path: { playerId } } })),
    update: (playerId, body) => api.done(client.PUT("/api/v1/players/{playerId}/preferences", { params: { path: { playerId } }, body })),
  };
}
