import type { Schemas, SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";

export type PromotionView = Schemas["PromotionView"];
export type DefinePromotionInput = Schemas["DefinePromotionRequest"];
export type CouponView = Schemas["CouponView"];
export type IssuedCoupon = Schemas["IssuedCoupon"];
export type RedeemedCoupon = Schemas["RedeemedCoupon"];
export type TournamentView = Schemas["TournamentView"];
export type StandingView = Schemas["StandingView"];
export type DefineTournamentInput = Schemas["DefineTournamentRequest"];

const PAGE_SIZE = 50;

interface CouponCursor {
  readonly beforeAt: string;
  readonly beforeId: string;
}

function decodeCursor(cursor: string | null): CouponCursor | null {
  if (!cursor) return null;
  try {
    const value = JSON.parse(cursor) as Partial<CouponCursor>;
    return typeof value.beforeAt === "string" && typeof value.beforeId === "string" ? { beforeAt: value.beforeAt, beforeId: value.beforeId } : null;
  } catch {
    return null;
  }
}

/** Promosyon kampanyaları ve free play kuponları (Spec 077). Kampanya tanımı ve kupon kararı dört gözdür. */
export interface PromoService {
  campaigns(): Promise<PromotionView[]>;
  defineCampaign(body: DefinePromotionInput): Promise<void>;
  decideCampaign(promotionId: string, approve: boolean, reasonCode: string): Promise<void>;
  setCampaignActive(promotionId: string, active: boolean, reasonCode: string): Promise<void>;
  issueCoupon(promotionId: string, couponId: string, playerId: string, reasonCode: string): Promise<IssuedCoupon>;
  coupons(status: string, cursor: string | null): Promise<CursorPage<CouponView>>;
  redeemCoupon(redeemRequestId: string, code: string, reasonCode: string): Promise<RedeemedCoupon>;
  voidCoupon(couponId: string, reasonCode: string): Promise<void>;
  decideCoupon(couponId: string, approve: boolean, reasonCode: string): Promise<void>;
}

export function createPromoService(api: SgtApi): PromoService {
  const { client } = api;
  const decision = (approve: boolean, reasonCode: string) => ({ approve, reasonCode });
  return {
    campaigns: () => api.data<PromotionView[]>(client.GET("/api/v1/loyalty/promotions", { params: { query: { take: PAGE_SIZE } } })),
    defineCampaign: (body) => api.done(client.POST("/api/v1/loyalty/promotions", { body })),
    decideCampaign: (promotionId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/loyalty/promotions/{promotionId}/decision", { params: { path: { promotionId } }, body: decision(approve, reasonCode) })),
    setCampaignActive: (promotionId, active, reasonCode) =>
      api.done(client.POST("/api/v1/loyalty/promotions/{promotionId}/active", { params: { path: { promotionId } }, body: { active, reasonCode } })),
    issueCoupon: (promotionId, couponId, playerId, reasonCode) =>
      api.data<IssuedCoupon>(client.POST("/api/v1/loyalty/promotions/{promotionId}/coupons", { params: { path: { promotionId } }, body: { couponId, playerId, reasonCode } })),
    async coupons(status, cursor) {
      const before = decodeCursor(cursor);
      const page = await api.data<Schemas["CouponPage"]>(
        client.GET("/api/v1/loyalty/coupons", { params: { query: { ...(status ? { status } : {}), ...(before ?? {}), take: PAGE_SIZE } } }),
      );
      const next = page.nextBeforeAt && page.nextBeforeId ? JSON.stringify({ beforeAt: page.nextBeforeAt, beforeId: page.nextBeforeId }) : null;
      return { items: page.items, nextCursor: next };
    },
    redeemCoupon: (redeemRequestId, code, reasonCode) =>
      api.data<RedeemedCoupon>(client.POST("/api/v1/loyalty/coupons/redeem", { body: { redeemRequestId, code, reasonCode } })),
    voidCoupon: (couponId, reasonCode) => api.done(client.POST("/api/v1/loyalty/coupons/{couponId}/void", { params: { path: { couponId } }, body: { reasonCode } })),
    decideCoupon: (couponId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/loyalty/coupons/{couponId}/decide", { params: { path: { couponId } }, body: decision(approve, reasonCode) })),
  };
}

/** Turnuva (Spec 078): tanım, kayıt/çekilme, başlatma, skor, bitiş talebi/onayı, sıralama. Ödül onayı dört göz. */
export interface TournamentService {
  list(): Promise<TournamentView[]>;
  define(body: DefineTournamentInput): Promise<void>;
  register(tournamentId: string, registrationId: string, playerId: string, reasonCode: string): Promise<void>;
  withdraw(tournamentId: string, playerId: string, reasonCode: string): Promise<void>;
  start(tournamentId: string, reasonCode: string): Promise<void>;
  score(tournamentId: string, playerId: string, score: number, reasonCode: string): Promise<void>;
  requestFinish(tournamentId: string, reasonCode: string): Promise<void>;
  decideFinish(tournamentId: string, approve: boolean, reasonCode: string): Promise<void>;
  standings(tournamentId: string): Promise<StandingView[]>;
}

export function createTournamentService(api: SgtApi): TournamentService {
  const { client } = api;
  return {
    list: () => api.data<TournamentView[]>(client.GET("/api/v1/loyalty/tournaments", { params: { query: { take: PAGE_SIZE } } })),
    define: (body) => api.done(client.POST("/api/v1/loyalty/tournaments", { body })),
    register: (tournamentId, registrationId, playerId, reasonCode) =>
      api.done(client.POST("/api/v1/loyalty/tournaments/{tournamentId}/registrations", { params: { path: { tournamentId } }, body: { registrationId, playerId, reasonCode } })),
    withdraw: (tournamentId, playerId, reasonCode) =>
      api.done(client.POST("/api/v1/loyalty/tournaments/{tournamentId}/withdrawals", { params: { path: { tournamentId } }, body: { playerId, reasonCode } })),
    start: (tournamentId, reasonCode) =>
      api.done(client.POST("/api/v1/loyalty/tournaments/{tournamentId}/start", { params: { path: { tournamentId } }, body: { reasonCode } })),
    score: (tournamentId, playerId, score, reasonCode) =>
      api.done(client.POST("/api/v1/loyalty/tournaments/{tournamentId}/scores", { params: { path: { tournamentId } }, body: { playerId, score, reasonCode } })),
    requestFinish: (tournamentId, reasonCode) =>
      api.done(client.POST("/api/v1/loyalty/tournaments/{tournamentId}/finish-requests", { params: { path: { tournamentId } }, body: { reasonCode } })),
    decideFinish: (tournamentId, approve, reasonCode) =>
      api.done(
        client.POST("/api/v1/loyalty/tournaments/{tournamentId}/finish-decision", {
          params: { path: { tournamentId } },
          body: { approve, reasonCode },
        }),
      ),
    standings: (tournamentId) => api.data<StandingView[]>(client.GET("/api/v1/loyalty/tournaments/{tournamentId}/standings", { params: { path: { tournamentId } } })),
  };
}
