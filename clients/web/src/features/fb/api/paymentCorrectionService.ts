import type { Schemas, SgtApi } from "@/shared/api/client";

export type PaymentCorrection = Schemas["PaymentCorrectionView"];

/**
 * Kapalı adisyon ödeme düzeltmesi (dört göz): yalnız Comp ödemesi ters kayıtla düzeltilir; adisyon satırı değişmez.
 * Uçlar: /fb/tabs/{tabId}/payments/{paymentId}/corrections, /fb/tabs/{tabId}/payment-corrections(/{requestId}/decision).
 */
export function createPaymentCorrectionService(api: SgtApi) {
  const { client } = api;
  return {
    list: (tabId: string) => api.data<PaymentCorrection[]>(client.GET("/api/v1/fb/tabs/{tabId}/payment-corrections", { params: { path: { tabId } } })),
    request: (tabId: string, paymentId: string, requestId: string, note: string, reasonCode: string) =>
      api.done(
        client.POST("/api/v1/fb/tabs/{tabId}/payments/{paymentId}/corrections", { params: { path: { tabId, paymentId } }, body: { requestId, note, reasonCode } }),
      ),
    decide: (tabId: string, requestId: string, approve: boolean, reasonCode: string) =>
      api.done(client.POST("/api/v1/fb/tabs/{tabId}/payment-corrections/{requestId}/decision", { params: { path: { tabId, requestId } }, body: { approve, reasonCode } })),
  };
}
