import type { Schemas, SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";
import { decodeHotelCursor, encodeHotelCursor, HOTEL_PAGE_SIZE } from "./hotelService";

export type GroupBlockView = Schemas["GroupBlockView"];
export type BlockLineView = Schemas["BlockLineView"];
export type BlockLineRequest = Schemas["BlockLineRequest"];
export type PackageView = Schemas["PackageView"];
export type PackageComponentRequest = Schemas["PackageComponentRequest"];
export type RoomKeyView = Schemas["RoomKeyView"];
export type ReservationExtrasView = Schemas["ReservationExtrasView"];
export type HousekeepingTaskView = Schemas["HousekeepingTaskView"];
export type RoomStatusReport = Schemas["RoomStatusReport"];
export type RoomStatusRow = Schemas["RoomStatusRow"];
export type UserLookupItem = Schemas["UserLookupItem"];

/** Kodlu alanların sunucu değerleri (Domain enum'ları). Etiket: `hotel.<alan>.<değer>` sözlük anahtarı. */
export const GUARANTEE_KINDS = ["None", "Deposit", "Card", "Company"] as const;
export const DEPARTURE_FEE_TYPES = ["Early", "Late"] as const;
export const HOUSEKEEPING_KINDS = ["Cleaning", "Inspection", "Turndown", "DeepClean"] as const;
export const HOUSEKEEPING_STATUSES = ["Assigned", "InProgress", "Done", "Cancelled"] as const;
export const PACKAGE_COMPONENT_KINDS = ["FoodBeverage", "Spa", "MeetingRoom", "Laundry", "Other"] as const;
export const GROUP_PAYMENT_METHODS = ["Cash", "Card", "BankTransfer"] as const;

type ApiCall = Parameters<SgtApi["data"]>[0];

export interface HousekeepingTaskFilter {
  readonly status?: string;
  readonly assignedTo?: string;
  readonly roomId?: string;
}

/** Ön büro ek uçları: değiştirme, garanti, oda değişimi, çıkış ücreti, walk-in, anahtar, grup bloğu, paket, kat görevi, oda panosu. */
export interface HotelFrontOfficeService {
  guarantee(reservationId: string, body: Schemas["SetGuaranteeRequest"]): Promise<void>;
  modify(reservationId: string, body: Schemas["ModifyReservationRequest"]): Promise<string>;
  moveRoom(reservationId: string, body: Schemas["MoveRoomRequest"]): Promise<void>;
  departureFee(reservationId: string, body: Schemas["DepartureFeeRequest"]): Promise<string>;
  extras(reservationId: string): Promise<ReservationExtrasView>;
  reservationKeys(reservationId: string): Promise<RoomKeyView[]>;
  issueKey(reservationId: string, body: Schemas["IssueKeyRequest"]): Promise<string>;
  cancelKey(keyId: string, reasonCode: string): Promise<void>;
  walkIn(body: Schemas["WalkInRequest"]): Promise<string>;
  groupBlocks(): Promise<GroupBlockView[]>;
  defineGroupBlock(body: Schemas["DefineGroupBlockRequest"]): Promise<string>;
  pickupRoom(blockId: string, body: Schemas["PickupBlockRoomRequest"]): Promise<string>;
  transferToMaster(blockId: string, body: Schemas["TransferToMasterRequest"]): Promise<void>;
  takeGroupPayment(blockId: string, body: Schemas["TakeGroupPaymentRequest"]): Promise<string>;
  closeGroupBlock(blockId: string, body: Schemas["CloseGroupBlockRequest"]): Promise<void>;
  packages(): Promise<PackageView[]>;
  definePackage(body: Schemas["DefinePackageRequest"]): Promise<string>;
  deactivatePackage(packageId: string, reasonCode: string): Promise<void>;
  packageReservation(body: Schemas["PackageReservationRequest"]): Promise<string>;
  housekeepingTasks(filter: HousekeepingTaskFilter, cursor: string | null): Promise<CursorPage<HousekeepingTaskView>>;
  assignTask(body: Schemas["AssignTaskRequest"]): Promise<string>;
  taskAction(taskId: string, action: "start" | "complete" | "cancel", reasonCode: string): Promise<void>;
  roomStatus(roomTypeId?: string): Promise<RoomStatusReport>;
  /** Belirli gündeki çıkışlar (salt okunur rapor sayfası; rapor yetkisi gerekir). */
  departures(date: string): Promise<Schemas["ReportPage"]>;
}

export function createHotelFrontOfficeService(api: SgtApi): HotelFrontOfficeService {
  const { client } = api;
  const reason = (reasonCode: string) => ({ reasonCode });
  const created = async (call: ApiCall) => (await api.data<Schemas["CreatedId"]>(call)).id;
  return {
    guarantee: (reservationId, body) =>
      api.done(client.POST("/api/v1/hotel/reservations/{reservationId}/guarantee", { params: { path: { reservationId } }, body })),
    modify: (reservationId, body) =>
      created(client.POST("/api/v1/hotel/reservations/{reservationId}/modify", { params: { path: { reservationId } }, body })),
    moveRoom: (reservationId, body) =>
      api.done(client.POST("/api/v1/hotel/reservations/{reservationId}/move-room", { params: { path: { reservationId } }, body })),
    departureFee: (reservationId, body) =>
      created(client.POST("/api/v1/hotel/reservations/{reservationId}/departure-fee", { params: { path: { reservationId } }, body })),
    extras: (reservationId) =>
      api.data<ReservationExtrasView>(client.GET("/api/v1/hotel/reservations/{reservationId}/extras", { params: { path: { reservationId } } })),
    reservationKeys: (reservationId) =>
      api.data<RoomKeyView[]>(client.GET("/api/v1/hotel/reservations/{reservationId}/keys", { params: { path: { reservationId } } })),
    issueKey: (reservationId, body) =>
      created(client.POST("/api/v1/hotel/reservations/{reservationId}/keys", { params: { path: { reservationId } }, body })),
    cancelKey: (keyId, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/keys/{keyId}/cancel", { params: { path: { keyId } }, body: reason(reasonCode) })),
    walkIn: (body) => created(client.POST("/api/v1/hotel/walk-ins", { body })),
    groupBlocks: () => api.data<GroupBlockView[]>(client.GET("/api/v1/hotel/group-blocks")),
    defineGroupBlock: (body) => created(client.POST("/api/v1/hotel/group-blocks", { body })),
    pickupRoom: (blockId, body) =>
      created(client.POST("/api/v1/hotel/group-blocks/{blockId}/rooms", { params: { path: { blockId } }, body })),
    transferToMaster: (blockId, body) =>
      api.done(client.POST("/api/v1/hotel/group-blocks/{blockId}/transfers", { params: { path: { blockId } }, body })),
    takeGroupPayment: (blockId, body) =>
      created(client.POST("/api/v1/hotel/group-blocks/{blockId}/payments", { params: { path: { blockId } }, body })),
    closeGroupBlock: (blockId, body) =>
      api.done(client.POST("/api/v1/hotel/group-blocks/{blockId}/close", { params: { path: { blockId } }, body })),
    packages: () => api.data<PackageView[]>(client.GET("/api/v1/hotel/packages")),
    definePackage: (body) => created(client.POST("/api/v1/hotel/packages", { body })),
    deactivatePackage: (packageId, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/packages/{packageId}/deactivate", { params: { path: { packageId } }, body: reason(reasonCode) })),
    packageReservation: (body) => created(client.POST("/api/v1/hotel/package-reservations", { body })),
    async housekeepingTasks(filter, cursor) {
      const before = decodeHotelCursor(cursor);
      const page = await api.data<Schemas["HousekeepingTaskPage"]>(
        client.GET("/api/v1/hotel/housekeeping/tasks", {
          params: {
            query: {
              ...(filter.status ? { status: filter.status } : {}),
              ...(filter.assignedTo ? { assignedTo: filter.assignedTo } : {}),
              ...(filter.roomId ? { roomId: filter.roomId } : {}),
              ...(before ? { beforeAt: before.at, beforeId: before.id } : {}),
              take: HOTEL_PAGE_SIZE,
            },
          },
        }),
      );
      return {
        items: page.items,
        nextCursor: page.nextBeforeAt && page.nextBeforeId ? encodeHotelCursor(page.nextBeforeAt, page.nextBeforeId) : null,
      };
    },
    assignTask: (body) => created(client.POST("/api/v1/hotel/housekeeping/tasks", { body })),
    taskAction(taskId, action, reasonCode) {
      const body = reason(reasonCode);
      if (action === "start") return api.done(client.POST("/api/v1/hotel/housekeeping/tasks/{taskId}/start", { params: { path: { taskId } }, body }));
      if (action === "complete") return api.done(client.POST("/api/v1/hotel/housekeeping/tasks/{taskId}/complete", { params: { path: { taskId } }, body }));
      return api.done(client.POST("/api/v1/hotel/housekeeping/tasks/{taskId}/cancel", { params: { path: { taskId } }, body }));
    },
    departures: (date) =>
      api.data<Schemas["ReportPage"]>(
        client.GET("/api/v1/reports/hotel-departures", { params: { query: { from: date, to: date, page: 1, pageSize: 100 } } }),
      ),
    roomStatus: (roomTypeId) =>
      api.data<RoomStatusReport>(client.GET("/api/v1/hotel/housekeeping/room-status", { params: { query: roomTypeId ? { roomTypeId } : {} } })),
  };
}
