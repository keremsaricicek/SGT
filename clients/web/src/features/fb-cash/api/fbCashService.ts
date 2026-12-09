import type { Schemas, SgtApi } from "@/shared/api/client";

export type FbCashReceipt = Schemas["FbCashReceiptView"];
export type FbCashReceiptPage = Schemas["FbCashReceiptPage"];

export const FB_CASH_STATUSES = ["Pending", "Applied", "Rejected"] as const;
export const FB_CASH_PAGE_SIZE = 50;

/** F&B nakit tahsilatı (Spec 033): açık vardiya yokken Pending kalan kayıt, kasiyerce kendi vardiyasına uygulanır. */
export interface FbCashService {
  list(filter: { status?: string; cursor?: string | null }): Promise<FbCashReceiptPage>;
  apply(paymentId: string, shiftId: string, reasonCode: string): Promise<void>;
}

export function createFbCashService(api: SgtApi): FbCashService {
  const { client } = api;
  return {
    list: ({ status, cursor }) =>
      api.data<FbCashReceiptPage>(
        client.GET("/api/v1/fb-cash", { params: { query: { ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: FB_CASH_PAGE_SIZE } } }),
      ),
    apply: (paymentId, shiftId, reasonCode) =>
      api.done(client.POST("/api/v1/fb-cash/{paymentId}/apply", { params: { path: { paymentId } }, body: { shiftId, reasonCode } })),
  };
}
