import type { Schemas, SgtApi } from "@/shared/api/client";

/** TITO bilet yaşam döngüsü ve nakit ödeme uçları (Spec 073). Kimlikler ekranda gösterilmez. */
export type TitoTicket = Schemas["TitoView"];
export type TitoRedemption = Schemas["TitoRedemption"];
export type TitoReconciliationLine = Schemas["TitoReconciliationLine"];
export type ExpireTitoReport = Schemas["ExpireTitoReport"];
export type TitoPayout = Schemas["StaffPayoutView"];

export const TITO_STATUSES = [
  "Issued",
  "VoidPending",
  "Voided",
  "RedeemApproval",
  "RedeemPending",
  "Redeemed",
  "RedeemedAtMachine",
  "Expired",
] as const;
export type TitoStatusCode = (typeof TITO_STATUSES)[number];

export const PAYOUT_STATUSES = ["Pending", "Applied", "Rejected"] as const;

export interface IssueTitoInput {
  readonly ticketId: string;
  readonly validationNumber: string;
  readonly assetNumber: string;
  /** Ondalık metin (tutar hesaplanmaz, yalnızca iletilir). */
  readonly amount: string;
  readonly currency: string;
  /** ISO 8601 (UTC). */
  readonly issuedAt: string;
  readonly validityDays: number | null;
}

export function createTitoService(api: SgtApi) {
  const { client } = api;
  return {
    list: (status: TitoStatusCode | null) =>
      api.data<TitoTicket[]>(client.GET("/api/v1/slot/tito", { params: { query: { status: status ?? undefined, take: 200 } } })),
    issue: (input: IssueTitoInput, reasonCode: string) => api.done(client.POST("/api/v1/slot/tito", { body: { ...input, reasonCode } })),
    redeemAtCage: (validationNumber: string, reasonCode: string) =>
      api.data<TitoRedemption>(client.POST("/api/v1/slot/tito/redeem", { body: { validationNumber, reasonCode } })),
    decideRedeem: (ticketId: string, approve: boolean, reasonCode: string) =>
      api.done(client.POST("/api/v1/slot/tito/{ticketId}/redeem-decision", { params: { path: { ticketId } }, body: { approve, reasonCode } })),
    machineRedeem: (validationNumber: string, assetNumber: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/slot/tito/machine-redeem", { body: { validationNumber, assetNumber, reasonCode } })),
    requestVoid: (ticketId: string, note: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/slot/tito/{ticketId}/void-requests", { params: { path: { ticketId } }, body: { note, reasonCode } })),
    decideVoid: (ticketId: string, approve: boolean, reasonCode: string) =>
      api.done(client.POST("/api/v1/slot/tito/{ticketId}/void-decision", { params: { path: { ticketId } }, body: { approve, reasonCode } })),
    expire: (reasonCode: string) => api.data<ExpireTitoReport>(client.POST("/api/v1/slot/tito/expire", { body: { reasonCode } })),
    reconciliation: (from: string, to: string) =>
      api.data<TitoReconciliationLine[]>(client.GET("/api/v1/slot/tito/reconciliation", { params: { query: { from, to } } })),
    payouts: (status: string | null, cursor: string | null) =>
      api.data<Schemas["StaffPayoutPage"]>(
        client.GET("/api/v1/tito-payouts", { params: { query: { status: status ?? undefined, cursor: cursor ?? undefined, limit: 50 } } }),
      ),
    pay: (payoutId: string, shiftId: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/tito-payouts/{payoutId}/pay", { params: { path: { payoutId } }, body: { shiftId, reasonCode } })),
  };
}
