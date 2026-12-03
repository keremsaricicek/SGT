import type { Schemas, SgtApi } from "@/shared/api/client";

export type CashCompPayout = Schemas["CashCompPayoutView"];
export type CashCompPayoutPage = Schemas["CashCompPayoutPage"];
export type CashCompPayoutResult = Schemas["CashCompPayoutResult"];

export const CASH_COMP_STATUSES = ["Pending", "AwaitingApproval", "Paid"] as const;
export const CASH_COMP_PAGE_SIZE = 50;

/** Nakit comp ödemesi (Spec 019/022): ödeme kasiyerce, eşik üstü ödeme ikinci kişi onayıyla. */
export interface CashCompsService {
  list(filter: { status?: string; cursor?: string | null }): Promise<CashCompPayoutPage>;
  pay(compId: string, shiftId: string, reasonCode: string): Promise<CashCompPayoutResult>;
  decide(compId: string, approve: boolean, reasonCode: string): Promise<void>;
}

export function createCashCompsService(api: SgtApi): CashCompsService {
  const { client } = api;
  return {
    list: ({ status, cursor }) =>
      api.data<CashCompPayoutPage>(
        client.GET("/api/v1/cash-comps", {
          params: { query: { ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: CASH_COMP_PAGE_SIZE } },
        }),
      ),
    pay: (compId, shiftId, reasonCode) =>
      api.data<CashCompPayoutResult>(
        client.POST("/api/v1/cash-comps/{compId}/payment", { params: { path: { compId } }, body: { shiftId, reasonCode } }),
      ),
    decide: (compId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/cash-comps/{compId}/decision", { params: { path: { compId } }, body: { approve, reasonCode } })),
  };
}
