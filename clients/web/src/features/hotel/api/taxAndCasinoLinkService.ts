import type { Schemas, SgtApi } from "@/shared/api/client";
import { decodeHotelCursor, encodeHotelCursor } from "./hotelService";

export type TaxProposalView = Schemas["TaxProposalView"];
export type TaxSettingsView = Schemas["TaxSettingsView"];
export type UnmatchedChargeView = Schemas["UnmatchedChargeView"];
export type UnmatchedChargePage = Schemas["UnmatchedChargePage"];
export type RoomView = Schemas["RoomView"];
export type ReservationView = Schemas["ReservationView"];

export const UNMATCHED_STATUSES = ["Pending", "Assigned", "Rejected"] as const;
export const TAX_PAGE_SIZE = 50;
export const UNMATCHED_PAGE_SIZE = 50;

/**
 * Otel vergi oranı (hotel.settings) ve eşleşmeyen F&B masrafı (hotel.folios) çağrıları.
 * Sunucu uçları: /hotel/settings/tax*, /hotel/unmatched-charges*. Oran metin olarak gönderilir (ondalık hassasiyet).
 */
export function createTaxAndCasinoLinkService(api: SgtApi) {
  const { client } = api;
  return {
    taxSettings: (cursor: string | null) =>
      api.data<TaxSettingsView>(client.GET("/api/v1/hotel/settings/tax", { params: { query: { ...(cursor ? { cursor } : {}), limit: TAX_PAGE_SIZE } } })),
    proposeTaxRate: (proposalId: string, ratePercent: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/hotel/settings/tax/proposals", { body: { proposalId, ratePercent, reasonCode } })),
    decideTaxRate: (proposalId: string, approve: boolean, reasonCode: string) =>
      api.done(client.POST("/api/v1/hotel/settings/tax/proposals/{proposalId}/decision", { params: { path: { proposalId } }, body: { approve, reasonCode } })),

    unmatched: (status: string, cursor: string | null) => {
      const at = decodeHotelCursor(cursor);
      return api.data<UnmatchedChargePage>(
        client.GET("/api/v1/hotel/unmatched-charges", {
          params: { query: { ...(status ? { status } : {}), ...(at ? { beforeAt: at.at, beforeId: at.id } : {}), take: UNMATCHED_PAGE_SIZE } },
        }),
      );
    },
    nextUnmatchedCursor: (page: UnmatchedChargePage): string | null =>
      page.nextBeforeAt && page.nextBeforeId ? encodeHotelCursor(page.nextBeforeAt, page.nextBeforeId) : null,
    assignUnmatched: (paymentId: string, reservationId: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/hotel/unmatched-charges/{paymentId}/assign", { params: { path: { paymentId } }, body: { reservationId, reasonCode } })),
    rejectUnmatched: (paymentId: string, note: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/hotel/unmatched-charges/{paymentId}/reject", { params: { path: { paymentId } }, body: { note, reasonCode } })),

    /** Eşleme için konaklayan rezervasyonlar (oda kimliği odaya çevrilir). */
    inHouseReservations: () =>
      api.data<Schemas["ReservationPage"]>(client.GET("/api/v1/hotel/reservations", { params: { query: { status: "CheckedIn", take: 100 } } })),
    rooms: () => api.data<RoomView[]>(client.GET("/api/v1/hotel/rooms", {})),
  };
}

export type TaxAndCasinoLinkService = ReturnType<typeof createTaxAndCasinoLinkService>;
