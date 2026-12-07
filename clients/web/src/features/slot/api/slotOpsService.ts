import type { Schemas, SgtApi } from "@/shared/api/client";

/** Jackpot / el ödemesi, sayım odası, oyuncu oturumu ve entegrasyon eşlemesi uçları (Spec 064–067). */

export const HANDPAY_KINDS = ["Jackpot", "CancelCredit"] as const;
export const HANDPAY_STATUSES = ["Pending", "Approved", "Rejected", "Paid"] as const;
export const VENDOR_SOURCES = ["Nexio"] as const;

export type HandpayKind = (typeof HANDPAY_KINDS)[number];
export type HandpayStatus = (typeof HANDPAY_STATUSES)[number];

export type SlotHandpay = Schemas["HandpayView"];
export type SlotDropCount = Schemas["DropCountView"];
export type SlotDropReversal = Schemas["DropReversalView"];
export type SlotVendorMapping = Schemas["VendorMappingView"];

/** Oturum satırı. Not: commit'li OpenAPI'de SlotSession şeması, Assistant'ın SessionView adıyla çakışıyor; tip burada elle tanımlanır. */
export interface SlotSession {
  readonly sessionId: string;
  readonly playerId: string;
  readonly assetNumber: string;
  readonly currency: string;
  readonly startedAt: string;
  readonly endedAt: string | null;
  readonly coinIn: number | string | null;
  readonly coinOut: number | string | null;
  readonly jackpot: number | string | null;
  readonly gamesPlayed: number | null;
  readonly theoreticalWin: number | string | null;
}

export interface RecordHandpayInput {
  readonly handpayId: string;
  readonly assetNumber: string;
  readonly kind: HandpayKind;
  readonly amount: string;
  readonly currency: string;
  /** ISO 8601 (UTC). */
  readonly occurredAt: string;
  readonly note: string;
  readonly taxPercent: string;
}

export interface RecordDropCountInput {
  readonly countId: string;
  readonly assetNumber: string;
  readonly counted: string;
  readonly note: string | null;
}

export interface CardInInput {
  readonly sessionId: string;
  readonly assetNumber: string;
  readonly playerId: string;
}

export function createSlotOpsService(api: SgtApi) {
  const { client } = api;
  return {
    async handpays(status: HandpayStatus | null): Promise<SlotHandpay[]> {
      return api.data<SlotHandpay[]>(
        client.GET("/api/v1/slot/handpays", { params: { query: { status: status ?? undefined, take: 200 } } }),
      );
    },
    recordHandpay: (input: RecordHandpayInput, reasonCode: string) =>
      api.done(client.POST("/api/v1/slot/handpays", { body: { ...input, playerId: null, reasonCode } })),
    decideHandpay: (handpayId: string, approve: boolean, reasonCode: string) =>
      api.done(client.POST("/api/v1/slot/handpays/{handpayId}/decide", { params: { path: { handpayId } }, body: { approve, reasonCode } })),

    dropCounts(machineId: string | null): Promise<SlotDropCount[]> {
      return api.data<SlotDropCount[]>(
        client.GET("/api/v1/slot/drop-counts", { params: { query: { machineId: machineId ?? undefined, take: 200 } } }),
      );
    },
    recordDropCount: (input: RecordDropCountInput, reasonCode: string) =>
      api.done(client.POST("/api/v1/slot/drop-counts", { body: { ...input, reasonCode } })),
    requestDropReversal: (countId: string, reversalId: string, note: string, reasonCode: string) =>
      api.done(
        client.POST("/api/v1/slot/drop-counts/{countId}/reversals", {
          params: { path: { countId } },
          body: { reversalId, note, reasonCode },
        }),
      ),
    dropReversals(): Promise<SlotDropReversal[]> {
      return api.data<SlotDropReversal[]>(client.GET("/api/v1/slot/drop-count-reversals", { params: { query: { take: 200 } } }));
    },
    decideDropReversal: (reversalId: string, approve: boolean, reasonCode: string) =>
      api.done(
        client.POST("/api/v1/slot/drop-count-reversals/{reversalId}/decide", {
          params: { path: { reversalId } },
          body: { approve, reasonCode },
        }),
      ),

    sessions(openOnly: boolean, playerId: string | null): Promise<SlotSession[]> {
      return api.data<SlotSession[]>(
        client.GET("/api/v1/slot/sessions", { params: { query: { openOnly, playerId: playerId ?? undefined, take: 200 } } }),
      );
    },
    cardIn: (input: CardInInput, reasonCode: string) =>
      api.done(client.POST("/api/v1/slot/sessions/card-in", { body: { ...input, reasonCode } })),
    cardOut: (sessionId: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/slot/sessions/{sessionId}/card-out", { params: { path: { sessionId } }, body: { reasonCode } })),

    vendorMappings(source: string): Promise<SlotVendorMapping[]> {
      return api.data<SlotVendorMapping[]>(
        client.GET("/api/v1/slot/integration/vendor-mappings", { params: { query: { source, take: 200 } } }),
      );
    },
    defineVendorMapping: (source: string, vendorMachineId: string, assetNumber: string, reasonCode: string) =>
      api.done(
        client.POST("/api/v1/slot/integration/vendor-mappings", { body: { source, vendorMachineId, assetNumber, reasonCode } }),
      ),
  };
}

export type SlotOpsService = ReturnType<typeof createSlotOpsService>;

/** Kasa el ödemesi (Finance StaffPayout, Kind=Handpay) kaydı. Kimlikler ekranda gösterilmez. */
export interface HandpayPayout {
  readonly id: string;
  readonly kind: string;
  readonly currency: string;
  readonly amount: number | string;
  readonly status: string;
  readonly errorCode: string | null;
  readonly occurredAt: string;
  readonly resolvedAt: string | null;
}

export function createHandpayPayoutService(api: SgtApi) {
  const { client } = api;
  return {
    async list(status: string | null): Promise<HandpayPayout[]> {
      const page = await api.data<{ items: HandpayPayout[] }>(
        client.GET("/api/v1/handpay-payouts", { params: { query: { status: status ?? undefined, limit: 100 } } }),
      );
      return page.items;
    },
    pay: (payoutId: string, shiftId: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/handpay-payouts/{payoutId}/pay", { params: { path: { payoutId } }, body: { shiftId, reasonCode } })),
  };
}
