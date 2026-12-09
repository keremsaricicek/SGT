import type { Schemas, SgtApi } from "@/shared/api/client";
import { parsePositiveAmount } from "@/shared/format/decimal";

export type FloorTable = Schemas["TableView"];
export type RunningRating = Schemas["RunningRatingView"];
export type TableChips = Schemas["TableChipsView"];
export type SeatChips = Schemas["SeatChipsView"];
export type HandInput = Schemas["RecordHandRequest"];
export type ChipAdjustmentInput = Schemas["ChipAdjustmentRequest"];
export type HandRecorded = Schemas["HandRecordedView"];

/** Koltuk sırası: numarasız koltuklar sona. */
export function sortSeats(seats: readonly SeatChips[]): SeatChips[] {
  return [...seats].sort((a, b) => Number(a.seat ?? 99) - Number(b.seat ?? 99));
}

/** Kazanç pozitif, kayıp negatif chip değişimidir; tutar pozitif girilir. Geçersizse null. */
export function signedChipDelta(direction: "win" | "loss", amount: string): string | null {
  const value = parsePositiveAmount(amount);
  if (!value) return null;
  return direction === "win" ? value : `-${value}`;
}

/**
 * Salon verisi (Spec 027, 028). El sonu, chip düzeltme ve rating bitirme yalnızca kayıtlı cihazdan yapılır;
 * cihaz sırrı X-Terminal-Key başlığıyla gider (terminal adı tek başına güvenilmez).
 */
export interface FloorService {
  tables(): Promise<FloorTable[]>;
  runningRatings(tableId?: string): Promise<RunningRating[]>;
  tableChips(tableId: string): Promise<TableChips>;
  recordHand(deviceKey: string, ratingId: string, body: HandInput): Promise<HandRecorded>;
  adjustChips(deviceKey: string, ratingId: string, body: ChipAdjustmentInput): Promise<HandRecorded>;
  finishFromHands(deviceKey: string, ratingId: string, reasonCode: string): Promise<void>;
}

export function createFloorService(api: SgtApi): FloorService {
  const { client } = api;
  const device = (deviceKey: string, ratingId: string) => ({ path: { ratingId }, header: { "X-Terminal-Key": deviceKey } });
  return {
    tables: () => api.data<FloorTable[]>(client.GET("/api/v1/floor/tables")),
    runningRatings: (tableId) =>
      api.data<RunningRating[]>(client.GET("/api/v1/floor/ratings/running", { params: { query: tableId ? { tableId } : {} } })),
    tableChips: (tableId) => api.data<TableChips>(client.GET("/api/v1/floor/tables/{tableId}/chips", { params: { path: { tableId } } })),
    recordHand: (deviceKey, ratingId, body) =>
      api.data<HandRecorded>(client.POST("/api/v1/floor/ratings/{ratingId}/hands", { params: device(deviceKey, ratingId), body })),
    adjustChips: (deviceKey, ratingId, body) =>
      api.data<HandRecorded>(client.POST("/api/v1/floor/ratings/{ratingId}/chips", { params: device(deviceKey, ratingId), body })),
    finishFromHands: (deviceKey, ratingId, reasonCode) =>
      api.done(client.POST("/api/v1/floor/ratings/{ratingId}/finish-from-hands", { params: device(deviceKey, ratingId), body: { reasonCode } })),
  };
}
