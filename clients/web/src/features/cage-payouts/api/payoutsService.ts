import type { Schemas, SgtApi } from "@/shared/api/client";

export type StaffPayoutView = Schemas["StaffPayoutView"];
export type HotelCashView = Schemas["HotelCashView"];

export const PAYOUT_PAGE_SIZE = 50;
export const PAYOUT_STATUSES = ["Pending", "Applied", "Rejected"] as const;
/** Personel ödemesi kapsamı: TITO ve el ödemeleri kendi ekranlarında; bu ekran yalnız bordro/avans. */
export const STAFF_KINDS = ["Payroll", "Advance"] as const;

/** Personel ödemesi (cage.staff_payouts) ve otel tahsilatının kasaya aktarımı (cage.hotel_cash). */
export function createPayoutsService(api: SgtApi) {
  const { client } = api;
  return {
    staffPayouts: (status: string, cursor: string | null) =>
      api.data<Schemas["StaffPayoutPage"]>(
        client.GET("/api/v1/staff-payouts", { params: { query: { ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: PAYOUT_PAGE_SIZE } } }),
      ),
    applyStaffPayout: (payoutId: string, method: "Cash" | "Bank", shiftId: string | null, reasonCode: string) =>
      api.done(client.POST("/api/v1/staff-payouts/{payoutId}/apply", { params: { path: { payoutId } }, body: { method, shiftId, reasonCode } })),
    hotelCash: (status: string, cursor: string | null) =>
      api.data<Schemas["HotelCashPage"]>(
        client.GET("/api/v1/hotel-cash", { params: { query: { ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: PAYOUT_PAGE_SIZE } } }),
      ),
    applyHotelCash: (movementId: string, shiftId: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/hotel-cash/{movementId}/apply", { params: { path: { movementId } }, body: { shiftId, reasonCode } })),
  };
}
