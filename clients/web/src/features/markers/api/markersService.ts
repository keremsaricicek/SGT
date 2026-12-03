import type { Schemas, SgtApi } from "@/shared/api/client";

export type Marker = Schemas["MarkerView"];
export type MarkerPage = Schemas["MarkerPage"];
export type MarkerInput = Schemas["MarkerRequest"];
export type RepaymentInput = Schemas["MarkerRepaymentRequest"];
export type RepaymentResult = Schemas["MarkerRepaymentResult"];
export type CryptoPurchase = Schemas["CryptoPurchaseView"];
export type CryptoPurchasePage = Schemas["CryptoPurchasePage"];
export type CryptoInput = Schemas["CryptoPurchaseRequest"];

export const MARKER_STATUSES = ["Pending", "Open", "Settled", "Rejected"] as const;
export const CRYPTO_STATUSES = ["Pending", "Approved", "Rejected"] as const;
export const CRYPTO_NETWORKS = ["BTC", "ETH", "USDT", "USDC"] as const;
const PAGE_SIZE = 50;

export interface ListFilter {
  readonly status?: string;
  readonly playerId?: string;
  readonly cursor?: string | null;
}

function query({ status, playerId, cursor }: ListFilter) {
  return { ...(status ? { status } : {}), ...(playerId ? { playerId } : {}), ...(cursor ? { cursor } : {}), limit: PAGE_SIZE };
}

/** Marker (kredi): istek, dört göz kararı, geri ödeme (Spec 018). */
export interface MarkersService {
  list(filter: ListFilter): Promise<MarkerPage>;
  request(body: MarkerInput): Promise<void>;
  decide(markerId: string, approve: boolean, reasonCode: string): Promise<void>;
  repay(markerId: string, body: RepaymentInput): Promise<RepaymentResult>;
}

export function createMarkersService(api: SgtApi): MarkersService {
  const { client } = api;
  return {
    list: (filter) => api.data<MarkerPage>(client.GET("/api/v1/markers", { params: { query: query(filter) } })),
    request: (body) => api.done(client.POST("/api/v1/markers", { body })),
    decide: (markerId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/markers/{markerId}/decision", { params: { path: { markerId } }, body: { approve, reasonCode } })),
    repay: (markerId, body) =>
      api.data<RepaymentResult>(client.POST("/api/v1/markers/{markerId}/repayments", { params: { path: { markerId } }, body })),
  };
}

/** Kripto ile chip alımı: oyuncu kriptoyu devreder, kur ile TRY karşılığı hesaplanır, ikinci kişi onaylar. */
export interface CryptoService {
  list(filter: ListFilter): Promise<CryptoPurchasePage>;
  request(body: CryptoInput): Promise<void>;
  decide(purchaseId: string, approve: boolean, reasonCode: string): Promise<void>;
}

export function createCryptoService(api: SgtApi): CryptoService {
  const { client } = api;
  return {
    list: (filter) => api.data<CryptoPurchasePage>(client.GET("/api/v1/crypto-purchases", { params: { query: query(filter) } })),
    request: (body) => api.done(client.POST("/api/v1/crypto-purchases", { body })),
    decide: (purchaseId, approve, reasonCode) =>
      api.done(
        client.POST("/api/v1/crypto-purchases/{purchaseId}/decision", { params: { path: { purchaseId } }, body: { approve, reasonCode } }),
      ),
  };
}
