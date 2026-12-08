import type { Schemas, SgtApi } from "@/shared/api/client";

export type ProgressiveView = Schemas["ProgressiveView"];
export type ProgressiveMovementView = Schemas["ProgressiveMovementView"];
export type ProgressiveHitView = Schemas["ProgressiveHitView"];
export type DefineProgressiveInput = Schemas["DefineProgressiveRequest"];
export type ProgressiveLevel = "Mini" | "Minor" | "Major" | "Grand";
export const PROGRESSIVE_LEVELS: readonly ProgressiveLevel[] = ["Mini", "Minor", "Major", "Grand"];

/** Progressive jackpot (Spec 075): vuruş tutarı talepte dondurulur; onaylayan beklenen tutarı gönderir (uyuşmazlık 409). */
export interface ProgressiveService {
  list(): Promise<ProgressiveView[]>;
  define(body: DefineProgressiveInput): Promise<void>;
  setActive(jackpotId: string, active: boolean, reasonCode: string): Promise<void>;
  contribute(jackpotId: string, requestId: string, contributionBase: number, reasonCode: string): Promise<void>;
  movements(jackpotId: string): Promise<ProgressiveMovementView[]>;
  requestHit(jackpotId: string, hitId: string, assetNumber: string, note: string | null, reasonCode: string): Promise<void>;
  hits(pendingOnly: boolean): Promise<ProgressiveHitView[]>;
  decideHit(hitId: string, approve: boolean, expectedAmount: number, reasonCode: string): Promise<void>;
}

export function createProgressiveService(api: SgtApi): ProgressiveService {
  const { client } = api;
  return {
    list: () => api.data<ProgressiveView[]>(client.GET("/api/v1/slot/progressives", { params: { query: { take: 100 } } })),
    define: (body) => api.done(client.POST("/api/v1/slot/progressives", { body })),
    setActive: (jackpotId, active, reasonCode) =>
      api.done(client.POST("/api/v1/slot/progressives/{jackpotId}/active", { params: { path: { jackpotId } }, body: { active, reasonCode } })),
    contribute: (jackpotId, requestId, contributionBase, reasonCode) =>
      api.data<Schemas["ContributionResult"]>(
        client.POST("/api/v1/slot/progressives/{jackpotId}/contributions", { params: { path: { jackpotId } }, body: { requestId, contributionBase, reasonCode } }),
      ).then(() => undefined),
    movements: (jackpotId) =>
      api.data<ProgressiveMovementView[]>(client.GET("/api/v1/slot/progressives/{jackpotId}/movements", { params: { path: { jackpotId }, query: { take: 50 } } })),
    requestHit: (jackpotId, hitId, assetNumber, note, reasonCode) =>
      api.done(
        client.POST("/api/v1/slot/progressives/{jackpotId}/hits", { params: { path: { jackpotId } }, body: { hitId, assetNumber, note, reasonCode } }),
      ),
    hits: (pendingOnly) => api.data<ProgressiveHitView[]>(client.GET("/api/v1/slot/progressive-hits", { params: { query: { pendingOnly, take: 50 } } })),
    decideHit: (hitId, approve, expectedAmount, reasonCode) =>
      api.done(
        client.POST("/api/v1/slot/progressive-hits/{hitId}/decide", { params: { path: { hitId } }, body: { approve, expectedAmount, reasonCode } }),
      ),
  };
}
