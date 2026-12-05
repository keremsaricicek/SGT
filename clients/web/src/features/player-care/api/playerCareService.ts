import type { Schemas, SgtApi } from "@/shared/api/client";

export type HostPlayer = Schemas["HostPlayerView"];
export type HostCandidate = Schemas["UserSummary"];
export type Birthday = Schemas["UpcomingBirthdayView"];
export type BirthdaysPublished = Schemas["BirthdaysPublished"];

export const BIRTHDAY_DAY_CHOICES = [7, 14, 30] as const;

/** Host portföyü, oyuncu tercihleri ve doğum günleri (Spec 005, 023). Değişiklikler gerekçe kodlu ve audit'lidir. */
export interface PlayerCareService {
  hostCandidates(): Promise<HostCandidate[]>;
  hostPlayers(hostUserId: string): Promise<HostPlayer[]>;
  assignHost(playerId: string, hostUserId: string | null, reasonCode: string): Promise<void>;
  birthdays(from: string, days: number): Promise<Birthday[]>;
  publishBirthdays(date: string | null, reasonCode: string): Promise<BirthdaysPublished>;
}

export function createPlayerCareService(api: SgtApi): PlayerCareService {
  const { client } = api;
  return {
    hostCandidates: () => api.data<HostCandidate[]>(client.GET("/api/v1/identity/users")),
    hostPlayers: (hostUserId) =>
      api.data<HostPlayer[]>(client.GET("/api/v1/players/hosts/{hostUserId}/players", { params: { path: { hostUserId } } })),
    assignHost: (playerId, hostUserId, reasonCode) =>
      api.done(client.PUT("/api/v1/players/{playerId}/host", { params: { path: { playerId } }, body: { hostUserId, reasonCode } })),
    birthdays: (from, days) => api.data<Birthday[]>(client.GET("/api/v1/players/birthdays", { params: { query: { from, days } } })),
    publishBirthdays: (date, reasonCode) =>
      api.data<BirthdaysPublished>(client.POST("/api/v1/players/birthdays/publish", { body: { date, reasonCode } })),
  };
}
