import type { Schemas, SgtApi } from "@/shared/api/client";

export type DirectComp = Schemas["DirectCompView"];
export type GiveCompInput = Schemas["GiveCompRequest"];
export type CompPolicy = Schemas["CompPolicyView"];
export type CompPolicyInput = Schemas["CompPolicyProposalRequest"];
export type LoyaltyRules = Schemas["LoyaltyRulesView"];
export type LoyaltyRulesInput = Schemas["LoyaltyRulesProposalRequest"];
export type ExpiryInput = Schemas["ExpirePointsRequest"];
export type ExpiryResult = Schemas["ExpiryResult"];
export type PointsAdjustmentInput = Schemas["PointsRequest"];

/** Puan düzeltme miktarı: pozitif ya da negatif tam sayı, sıfır olamaz. */
export function parsePointsDelta(value: string): number | null {
  const text = value.trim();
  if (!/^[+-]?\d{1,9}$/.test(text)) return null;
  const n = Number(text);
  return n === 0 ? null : n;
}

export const COMP_KINDS = ["Food", "Room", "Transport", "Cashback", "Cash"] as const;
export const COMP_STATUSES = ["Granted", "Pending", "Approved", "Rejected"] as const;
const PAGE_SIZE = 50;

export interface CompCursor {
  readonly beforeAt: string;
  readonly beforeId: string;
}

/** Sunucunun (beforeAt, beforeId) imleci tek metin imleç olarak taşınır; ortak imleçli liste kancası bununla çalışır. */
export function encodeCompCursor(beforeAt: string, beforeId: string): string {
  return JSON.stringify({ beforeAt, beforeId });
}

export function decodeCompCursor(cursor: string): CompCursor | null {
  try {
    const value = JSON.parse(cursor) as Partial<CompCursor>;
    return typeof value.beforeAt === "string" && typeof value.beforeId === "string" ? { beforeAt: value.beforeAt, beforeId: value.beforeId } : null;
  } catch {
    return null;
  }
}

export interface DirectCompPageView {
  readonly items: readonly DirectComp[];
  readonly nextCursor: string | null;
}

/** Karar formunda seçilecek bekleyen öneri/talep: kimlik elle yazılmaz; özet yalnız sayı/ad içerir (kişisel veri yok). */
export interface PendingProposal {
  readonly id: string;
  readonly requestedAt: string;
  readonly summary: string;
}

/** Doğrudan comp ve loyalty kuralları/politikası (Spec 022, 025). Politika ve kural değişikliği öner/onayla (dört göz). */
export interface LoyaltyService {
  directComps(filter: { status?: string; cursor: string | null }): Promise<DirectCompPageView>;
  giveComp(body: GiveCompInput): Promise<void>;
  decideComp(compId: string, approve: boolean, reasonCode: string): Promise<void>;
  policy(): Promise<CompPolicy>;
  proposePolicy(body: CompPolicyInput): Promise<void>;
  decidePolicy(proposalId: string, approve: boolean, reasonCode: string): Promise<void>;
  rules(): Promise<LoyaltyRules>;
  proposeRules(body: LoyaltyRulesInput): Promise<void>;
  decideRules(proposalId: string, approve: boolean, reasonCode: string): Promise<void>;
  pendingRuleProposals(): Promise<PendingProposal[]>;
  pendingPolicyProposals(): Promise<PendingProposal[]>;
  pendingAdjustments(): Promise<PendingProposal[]>;
  expirePoints(body: ExpiryInput): Promise<ExpiryResult>;
  requestPointsAdjustment(body: PointsAdjustmentInput): Promise<string>;
  decidePointsAdjustment(requestId: string, approve: boolean, reasonCode: string): Promise<void>;
}

export function createLoyaltyService(api: SgtApi): LoyaltyService {
  const { client } = api;
  const decision = (approve: boolean, reasonCode: string) => ({ approve, reasonCode });
  return {
    async directComps({ status, cursor }) {
      const before = cursor ? decodeCompCursor(cursor) : null;
      const page = await api.data<Schemas["DirectCompPage"]>(
        client.GET("/api/v1/loyalty/direct-comps", {
          params: { query: { ...(status ? { status } : {}), ...(before ?? {}), take: PAGE_SIZE } },
        }),
      );
      const next = page.nextBeforeAt && page.nextBeforeId ? encodeCompCursor(page.nextBeforeAt, page.nextBeforeId) : null;
      return { items: page.items, nextCursor: next };
    },
    giveComp: (body) => api.done(client.POST("/api/v1/loyalty/direct-comps", { body })),
    decideComp: (compId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/loyalty/direct-comps/{compId}/decision", { params: { path: { compId } }, body: decision(approve, reasonCode) })),
    policy: () => api.data<CompPolicy>(client.GET("/api/v1/loyalty/comp-policy")),
    proposePolicy: (body) => api.done(client.POST("/api/v1/loyalty/comp-policy/proposals", { body })),
    decidePolicy: (proposalId, approve, reasonCode) =>
      api.done(
        client.POST("/api/v1/loyalty/comp-policy/proposals/{proposalId}/decision", { params: { path: { proposalId } }, body: decision(approve, reasonCode) }),
      ),
    rules: () => api.data<LoyaltyRules>(client.GET("/api/v1/loyalty/rules")),
    proposeRules: (body) => api.done(client.POST("/api/v1/loyalty/rules/proposals", { body })),
    decideRules: (proposalId, approve, reasonCode) =>
      api.done(
        client.POST("/api/v1/loyalty/rules/proposals/{proposalId}/decision", { params: { path: { proposalId } }, body: decision(approve, reasonCode) }),
      ),
    async pendingRuleProposals() {
      const page = await api.data<Schemas["RuleProposalPage"]>(client.GET("/api/v1/loyalty/rules/proposals", { params: { query: { status: "Pending", take: PAGE_SIZE } } }));
      return page.items.map((p) => ({
        id: p.proposalId,
        requestedAt: p.requestedAt,
        summary: `${p.tryPerPoint} · ${p.minRedeemPoints}–${p.maxRedeemPoints} · ${p.silverFrom}/${p.goldFrom}/${p.platinumFrom} · ${p.expiryMonths}`,
      }));
    },
    async pendingPolicyProposals() {
      const page = await api.data<Schemas["CompPolicyProposalPage"]>(
        client.GET("/api/v1/loyalty/comp-policy/proposals", { params: { query: { status: "Pending", take: PAGE_SIZE } } }),
      );
      return page.items.map((p) => ({ id: p.proposalId, requestedAt: p.requestedAt, summary: `${p.maxPerComp} · ${p.approvalThreshold} · ${p.dailyUserLimit}` }));
    },
    async pendingAdjustments() {
      const page = await api.data<Schemas["PointsAdjustmentPage"]>(client.GET("/api/v1/loyalty/adjustments", { params: { query: { status: "Pending", take: PAGE_SIZE } } }));
      return page.items.map((a) => ({ id: a.id, requestedAt: a.requestedAt, summary: `${Number(a.points) > 0 ? "+" : ""}${a.points} · ${a.text}` }));
    },
    expirePoints: (body) => api.data<ExpiryResult>(client.POST("/api/v1/loyalty/jobs/expire-points", { body })),
    requestPointsAdjustment: async (body) => (await api.data<Schemas["CreatedId"]>(client.POST("/api/v1/loyalty/adjustments", { body }))).id,
    decidePointsAdjustment: (requestId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/loyalty/adjustments/{requestId}/decision", { params: { path: { requestId } }, body: decision(approve, reasonCode) })),
  };
}
