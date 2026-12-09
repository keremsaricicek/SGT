import type { Schemas, SgtApi } from "@/shared/api/client";

export type PromoCashMovement = Schemas["PromoCashView"];
export type PromoCashPage = Schemas["PromoCashPage"];

export const PROMO_CASH_STATUSES = ["Pending", "Applied", "Rejected"] as const;
export const PROMO_CASH_KINDS = ["EntryFee", "EntryFeeRefund", "Prize", "FreePlay"] as const;
export const PROMO_CASH_PAGE_SIZE = 50;

/** Promosyon nakdi (Finance PromoCash): turnuva giriş/iade/ödül hareketleri. Bekleyen nakit kasiyerin açık vardiyasına uygulanır. */
export interface PromoCashService {
  list(filter: { status?: string; kind?: string; cursor?: string | null }): Promise<PromoCashPage>;
  apply(movementId: string, shiftId: string, reasonCode: string): Promise<void>;
}

export function createPromoCashService(api: SgtApi): PromoCashService {
  const { client } = api;
  return {
    list: ({ status, kind, cursor }) =>
      api.data<PromoCashPage>(
        client.GET("/api/v1/promo-cash", {
          params: { query: { ...(status ? { status } : {}), ...(kind ? { kind } : {}), ...(cursor ? { cursor } : {}), limit: PROMO_CASH_PAGE_SIZE } },
        }),
      ),
    apply: (movementId, shiftId, reasonCode) =>
      api.done(client.POST("/api/v1/promo-cash/{movementId}/apply", { params: { path: { movementId } }, body: { shiftId, reasonCode } })),
  };
}
