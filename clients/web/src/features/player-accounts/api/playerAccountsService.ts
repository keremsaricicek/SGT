import type { Schemas, SgtApi } from "@/shared/api/client";

export type PlayerAccount = Schemas["PlayerAccountView"];
export type AccountTransaction = Schemas["AccountTransactionView"];
export type AccountTransactionPage = Schemas["AccountTransactionPage"];
export type AccountTransactionResult = Schemas["AccountTransactionResult"];
export type AccountReconciliation = Schemas["AccountReconciliation"];
export type ReconciliationLine = Schemas["ReconciliationLine"];
export type RejectedHand = Schemas["RejectedHandView"];
export type RejectedHandPage = Schemas["RejectedHandPage"];
export type CageInput = Schemas["AccountCageRequest"];
export type PlaqueInput = Schemas["PlaqueExchangeRequest"];
export type DiscountInput = Schemas["DiscountRequest"];

export const ACCOUNT_TRANSACTION_KINDS = ["BuyIn", "PlaqueExchange", "HandResult", "CashOut", "Discount", "MarkerIssue", "MarkerRepayment", "CryptoPurchase", "ChipAdjustment"] as const;
export const REJECTED_HAND_STATUSES = ["Retryable", "Rejected", "Applied"] as const;
const PAGE_SIZE = 50;

/** Dört gözlü karar bekleyen hesap işlemleri: Discount ve ChipAdjustment (diğerleri kendi ekranlarında karar alır). */
export function decisionEndpointFor(kind: string): "discount" | "chipAdjustment" | null {
  if (kind === "Discount") return "discount";
  if (kind === "ChipAdjustment") return "chipAdjustment";
  return null;
}

/** Karar yetkisinin ekran kodu. */
export function decisionScreenFor(kind: string): string | null {
  const endpoint = decisionEndpointFor(kind);
  return endpoint === "discount" ? "account.discount" : endpoint === "chipAdjustment" ? "account.chipadjust" : null;
}

export interface PlayerAccountsService {
  account(playerId: string): Promise<PlayerAccount>;
  transactions(playerId: string, filter: { kind?: string; cursor?: string | null }): Promise<AccountTransactionPage>;
  buyIn(playerId: string, body: CageInput): Promise<AccountTransactionResult>;
  cashOut(playerId: string, body: CageInput): Promise<AccountTransactionResult>;
  exchangePlaque(playerId: string, body: PlaqueInput): Promise<AccountTransactionResult>;
  requestDiscount(playerId: string, body: DiscountInput): Promise<void>;
  decide(kind: string, transactionId: string, approve: boolean, reasonCode: string): Promise<void>;
  reconciliation(range: { from: string | null; to: string | null }): Promise<AccountReconciliation>;
  rejectedHands(filter: { status?: string; cursor?: string | null }): Promise<RejectedHandPage>;
  reapply(requestId: string, reasonCode: string): Promise<void>;
}

export function createPlayerAccountsService(api: SgtApi): PlayerAccountsService {
  const { client } = api;
  const path = (playerId: string) => ({ params: { path: { playerId } } });
  return {
    account: (playerId) => api.data<PlayerAccount>(client.GET("/api/v1/player-accounts/{playerId}", path(playerId))),
    transactions: (playerId, { kind, cursor }) =>
      api.data<AccountTransactionPage>(
        client.GET("/api/v1/player-accounts/{playerId}/transactions", {
          params: { path: { playerId }, query: { ...(kind ? { kind } : {}), ...(cursor ? { cursor } : {}), limit: PAGE_SIZE } },
        }),
      ),
    buyIn: (playerId, body) => api.data<AccountTransactionResult>(client.POST("/api/v1/player-accounts/{playerId}/buy-ins", { ...path(playerId), body })),
    cashOut: (playerId, body) => api.data<AccountTransactionResult>(client.POST("/api/v1/player-accounts/{playerId}/cash-outs", { ...path(playerId), body })),
    exchangePlaque: (playerId, body) =>
      api.data<AccountTransactionResult>(client.POST("/api/v1/player-accounts/{playerId}/plaque-exchanges", { ...path(playerId), body })),
    requestDiscount: (playerId, body) => api.done(client.POST("/api/v1/player-accounts/{playerId}/discounts", { ...path(playerId), body })),
    decide(kind, transactionId, approve, reasonCode) {
      const params = { path: { transactionId } };
      const body = { approve, reasonCode };
      return decisionEndpointFor(kind) === "chipAdjustment"
        ? api.done(client.POST("/api/v1/player-accounts/chip-adjustments/{transactionId}/decision", { params, body }))
        : api.done(client.POST("/api/v1/player-accounts/discounts/{transactionId}/decision", { params, body }));
    },
    reconciliation: ({ from, to }) =>
      api.data<AccountReconciliation>(
        client.GET("/api/v1/player-accounts/reconciliation", { params: { query: { ...(from ? { from } : {}), ...(to ? { to } : {}) } } }),
      ),
    rejectedHands: ({ status, cursor }) =>
      api.data<RejectedHandPage>(
        client.GET("/api/v1/player-accounts/rejected-hands", {
          params: { query: { ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: PAGE_SIZE } },
        }),
      ),
    reapply: (requestId, reasonCode) =>
      api.done(client.POST("/api/v1/player-accounts/rejected-hands/{requestId}/reapply", { params: { path: { requestId } }, body: { reasonCode } })),
  };
}
