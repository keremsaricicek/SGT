import type { Schemas, SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";

export const HOTEL_PAGE_SIZE = 50;
const CURSOR_SEPARATOR = "|";

/** Sayfalama imleci: (beforeAt, beforeId) ya da (beforeStart, beforeId) çifti tek metne çevrilir. */
export function encodeHotelCursor(at: string, id: string): string {
  return `${at}${CURSOR_SEPARATOR}${id}`;
}

export function decodeHotelCursor(cursor: string | null | undefined): { at: string; id: string } | null {
  if (!cursor) return null;
  const index = cursor.lastIndexOf(CURSOR_SEPARATOR);
  if (index <= 0) return null;
  return { at: cursor.slice(0, index), id: cursor.slice(index + 1) };
}

function toPage<T>(items: readonly T[], at: string | null | undefined, id: string | null | undefined): CursorPage<T> {
  return { items, nextCursor: at && id ? encodeHotelCursor(at, id) : null };
}

export type RoomTypeView = Schemas["RoomTypeView"];
export type RoomView = Schemas["RoomView"];
export type GuestView = Schemas["GuestView"];
export type GuestProfileView = Schemas["GuestProfileView"];
export type UpdateGuestProfileInput = Schemas["UpdateGuestProfileRequest"];

/** Misafir VIP seviyesi (sunucudaki kod kümesi). */
export const GUEST_VIP_LEVELS = ["None", "Vip", "Vvip"] as const;
/** Serbest metin sınırları (sunucuyla aynı). */
export const GUEST_PREFERENCES_MAX = 500;
export const GUEST_NOTES_MAX = 1000;
export type GuestPage = Schemas["GuestPage"];
export type ReservationView = Schemas["ReservationView"];
export type ReservationItem = Schemas["ReservationPage"]["items"][number];
export type FolioView = Schemas["FolioView"];
export type FolioEntryView = Schemas["FolioEntryView"];
export type FolioReversalView = Schemas["FolioReversalView"];
export type MaintenanceView = Schemas["MaintenanceView"];
export type ServiceResourceView = Schemas["ServiceResourceView"];
export type ServiceBookingView = Schemas["ServiceBookingView"];
export type AvailabilityView = Schemas["AvailabilityView"];
export type RatePlanView = Schemas["RatePlanView"];
export type RateSeasonView = Schemas["RateSeasonView"];
export type StayQuoteView = Schemas["StayQuoteView"];
export type NightAuditView = Schemas["NightAuditView"];
export type NightAuditScheduleView = Schemas["NightAuditScheduleView"];
export type InvoiceSummaryView = Schemas["InvoiceSummaryView"];
export type InvoiceView = Schemas["InvoiceView"];
export type InvoiceLineView = Schemas["InvoiceLineView"];
export type IssuedInvoice = Schemas["IssuedInvoice"];
export type FolioSummaryView = Schemas["FolioSummaryView"];
export type CityLedgerAccountView = Schemas["CityLedgerAccountView"];
export type CityLedgerDetailView = Schemas["CityLedgerDetailView"];
export type CityLedgerEntryView = Schemas["CityLedgerEntryView"];
export type TransferToCityLedgerResult = Schemas["TransferToCityLedgerResult"];
export type SettleCityLedgerResult = Schemas["SettleCityLedgerResult"];

/** Gece denetimi geçmişi sayfa boyutu (sunucu varsayılanıyla aynı). */
export const NIGHT_AUDIT_PAGE_SIZE = 30;

export interface ReservationFilter {
  readonly status?: string;
  readonly roomTypeId?: string;
  readonly arrivalFrom?: string;
  readonly arrivalTo?: string;
}

/** Otel (S Vista) uçları: oda tipi/envanter, misafir, rezervasyon, folio, kat hizmeti, bakım, hizmet kaynakları. */
export interface HotelService {
  roomTypes(): Promise<RoomTypeView[]>;
  defineRoomType(body: Schemas["DefineRoomTypeRequest"]): Promise<void>;
  rooms(roomTypeId?: string): Promise<RoomView[]>;
  defineRoom(body: Schemas["DefineRoomRequest"]): Promise<void>;
  guests(term: string): Promise<GuestPage>;
  guest(guestId: string): Promise<GuestView>;
  guestProfile(guestId: string): Promise<GuestProfileView>;
  updateGuestProfile(guestId: string, body: UpdateGuestProfileInput): Promise<void>;
  registerGuest(body: Schemas["RegisterGuestRequest"]): Promise<void>;
  reservations(filter: ReservationFilter, cursor: string | null): Promise<CursorPage<ReservationItem>>;
  reservation(reservationId: string): Promise<ReservationView>;
  availability(roomTypeId: string, from: string, to: string): Promise<AvailabilityView>;
  createReservation(body: Schemas["CreateReservationRequest"]): Promise<void>;
  decide(reservationId: string, approve: boolean, reasonCode: string): Promise<void>;
  cancel(reservationId: string, reasonCode: string): Promise<void>;
  noShow(reservationId: string, reasonCode: string): Promise<void>;
  assignGuest(reservationId: string, guestId: string, reasonCode: string): Promise<void>;
  checkIn(reservationId: string, roomId: string, reasonCode: string): Promise<void>;
  checkOut(reservationId: string, reasonCode: string): Promise<void>;
  folio(folioId: string): Promise<FolioView>;
  postCharge(reservationId: string, body: Schemas["PostChargeRequest"]): Promise<void>;
  postNights(reservationId: string, reasonCode: string): Promise<void>;
  takePayment(reservationId: string, body: Schemas["TakePaymentRequest"]): Promise<void>;
  requestReversal(folioId: string, body: Schemas["RequestReversalRequest"]): Promise<void>;
  decideReversal(folioId: string, requestId: string, approve: boolean, reasonCode: string): Promise<void>;
  housekeeping(roomId: string, action: "start" | "finish" | "inspect", reasonCode: string): Promise<void>;
  maintenance(status: string, cursor: string | null): Promise<CursorPage<MaintenanceView>>;
  createMaintenance(body: Schemas["CreateMaintenanceRequest"]): Promise<void>;
  startMaintenance(requestId: string, reasonCode: string): Promise<void>;
  resolveMaintenance(requestId: string, reasonCode: string): Promise<void>;
  serviceResources(): Promise<ServiceResourceView[]>;
  defineServiceResource(body: Schemas["DefineServiceResourceRequest"]): Promise<void>;
  serviceBookings(resourceId: string, from: string, to: string, cursor: string | null): Promise<CursorPage<ServiceBookingView>>;
  bookService(body: Schemas["BookServiceRequest"]): Promise<void>;
  completeBooking(bookingId: string, reasonCode: string): Promise<void>;
  cancelBooking(bookingId: string, reasonCode: string): Promise<void>;
  noShowBooking(bookingId: string, reasonCode: string): Promise<void>;
  updateRoomType(roomTypeId: string, body: Schemas["UpdateRoomTypeRequest"]): Promise<void>;
  setRoomTypeActive(roomTypeId: string, active: boolean, reasonCode: string): Promise<void>;
  updateRoom(roomId: string, body: Schemas["UpdateRoomRequest"]): Promise<void>;
  setRoomActive(roomId: string, active: boolean, reasonCode: string): Promise<void>;
  ratePlans(roomTypeId?: string): Promise<RatePlanView[]>;
  defineRatePlan(body: Schemas["DefineRatePlanRequest"]): Promise<void>;
  addRateSeason(ratePlanId: string, body: Schemas["AddRateSeasonRequest"]): Promise<void>;
  setRatePlanActive(ratePlanId: string, active: boolean, reasonCode: string): Promise<void>;
  quote(roomTypeId: string, ratePlanId: string | null, arrival: string, departure: string): Promise<StayQuoteView>;
  runNightAudit(body: Schemas["RunNightAuditRequest"]): Promise<NightAuditView>;
  /** Gece denetimi zamanlayıcısı (hotel.night_audit:configure). */
  nightAuditSettings(): Promise<NightAuditScheduleView>;
  configureNightAudit(body: Schemas["NightAuditScheduleRequest"]): Promise<void>;
  nightAudits(cursor: string | null): Promise<CursorPage<NightAuditView>>;
  invoices(cursor: string | null): Promise<CursorPage<InvoiceSummaryView>>;
  invoice(invoiceId: string): Promise<InvoiceView>;
  issueInvoice(folioId: string, body: Schemas["IssueInvoiceRequest"]): Promise<IssuedInvoice>;
  issueReceipt(folioId: string, entryId: string, body: Schemas["IssueReceiptRequest"]): Promise<IssuedInvoice>;
  reservationFolios(reservationId: string): Promise<FolioSummaryView[]>;
  openSplitFolio(reservationId: string, body: Schemas["OpenSplitFolioRequest"]): Promise<void>;
  transferCharge(folioId: string, body: Schemas["TransferChargeRequest"]): Promise<void>;
  cityLedgerAccounts(): Promise<CityLedgerAccountView[]>;
  cityLedgerAccount(accountId: string): Promise<CityLedgerDetailView>;
  defineCityLedgerAccount(body: Schemas["DefineCityLedgerAccountRequest"]): Promise<void>;
  transferToCityLedger(folioId: string, body: Schemas["TransferToCityLedgerRequest"]): Promise<TransferToCityLedgerResult>;
  settleCityLedger(accountId: string, body: Schemas["SettleCityLedgerRequest"]): Promise<SettleCityLedgerResult>;
}

export function createHotelService(api: SgtApi): HotelService {
  const { client } = api;
  const reason = (reasonCode: string) => ({ reasonCode });
  return {
    roomTypes: () => api.data<RoomTypeView[]>(client.GET("/api/v1/hotel/room-types")),
    defineRoomType: (body) => api.done(client.POST("/api/v1/hotel/room-types", { body })),
    rooms: (roomTypeId) => api.data<RoomView[]>(client.GET("/api/v1/hotel/rooms", { params: { query: roomTypeId ? { roomTypeId } : {} } })),
    defineRoom: (body) => api.done(client.POST("/api/v1/hotel/rooms", { body })),
    guests: (term) => api.data<GuestPage>(client.GET("/api/v1/hotel/guests", { params: { query: { term, limit: 50 } } })),
    guest: (guestId) => api.data<GuestView>(client.GET("/api/v1/hotel/guests/{guestId}", { params: { path: { guestId } } })),
    guestProfile: (guestId) => api.data<GuestProfileView>(client.GET("/api/v1/hotel/guests/{guestId}/profile", { params: { path: { guestId } } })),
    updateGuestProfile: (guestId, body) => api.done(client.PUT("/api/v1/hotel/guests/{guestId}/profile", { params: { path: { guestId } }, body })),
    registerGuest: (body) => api.done(client.POST("/api/v1/hotel/guests", { body })),
    async reservations(filter, cursor) {
      const before = decodeHotelCursor(cursor);
      const page = await api.data<Schemas["ReservationPage"]>(
        client.GET("/api/v1/hotel/reservations", {
          params: {
            query: {
              ...(filter.status ? { status: filter.status } : {}),
              ...(filter.roomTypeId ? { roomTypeId: filter.roomTypeId } : {}),
              ...(filter.arrivalFrom ? { arrivalFrom: filter.arrivalFrom } : {}),
              ...(filter.arrivalTo ? { arrivalTo: filter.arrivalTo } : {}),
              ...(before ? { beforeAt: before.at, beforeId: before.id } : {}),
              take: HOTEL_PAGE_SIZE,
            },
          },
        }),
      );
      return toPage(page.items, page.nextBeforeAt, page.nextBeforeId);
    },
    reservation: (reservationId) =>
      api.data<ReservationView>(client.GET("/api/v1/hotel/reservations/{reservationId}", { params: { path: { reservationId } } })),
    availability: (roomTypeId, from, to) =>
      api.data<AvailabilityView>(client.GET("/api/v1/hotel/availability", { params: { query: { roomTypeId, from, to } } })),
    createReservation: (body) => api.done(client.POST("/api/v1/hotel/reservations", { body })),
    decide: (reservationId, approve, reasonCode) =>
      api.done(
        client.POST("/api/v1/hotel/reservations/{reservationId}/decision", { params: { path: { reservationId } }, body: { approve, reasonCode } }),
      ),
    cancel: (reservationId, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/reservations/{reservationId}/cancel", { params: { path: { reservationId } }, body: reason(reasonCode) })),
    noShow: (reservationId, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/reservations/{reservationId}/no-show", { params: { path: { reservationId } }, body: reason(reasonCode) })),
    assignGuest: (reservationId, guestId, reasonCode) =>
      api.done(
        client.POST("/api/v1/hotel/reservations/{reservationId}/guest", { params: { path: { reservationId } }, body: { guestId, reasonCode } }),
      ),
    checkIn: (reservationId, roomId, reasonCode) =>
      api.done(
        client.POST("/api/v1/hotel/reservations/{reservationId}/check-in", { params: { path: { reservationId } }, body: { roomId, reasonCode } }),
      ),
    checkOut: (reservationId, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/reservations/{reservationId}/check-out", { params: { path: { reservationId } }, body: reason(reasonCode) })),
    folio: (folioId) => api.data<FolioView>(client.GET("/api/v1/hotel/folios/{folioId}", { params: { path: { folioId } } })),
    postCharge: (reservationId, body) =>
      api.done(client.POST("/api/v1/hotel/folios/{reservationId}/charges", { params: { path: { reservationId } }, body })),
    postNights: (reservationId, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/folios/{reservationId}/nights", { params: { path: { reservationId } }, body: reason(reasonCode) })),
    takePayment: (reservationId, body) =>
      api.done(client.POST("/api/v1/hotel/folios/{reservationId}/payments", { params: { path: { reservationId } }, body })),
    requestReversal: (folioId, body) =>
      api.done(client.POST("/api/v1/hotel/folios/{folioId}/reversals", { params: { path: { folioId } }, body })),
    decideReversal: (folioId, requestId, approve, reasonCode) =>
      api.done(
        client.POST("/api/v1/hotel/folios/{folioId}/reversals/{requestId}/decision", {
          params: { path: { folioId, requestId } },
          body: { approve, reasonCode },
        }),
      ),
    housekeeping: (roomId, action, reasonCode) => {
      const body = reason(reasonCode);
      if (action === "start") return api.done(client.POST("/api/v1/hotel/rooms/{roomId}/housekeeping/start", { params: { path: { roomId } }, body }));
      if (action === "finish") return api.done(client.POST("/api/v1/hotel/rooms/{roomId}/housekeeping/finish", { params: { path: { roomId } }, body }));
      return api.done(client.POST("/api/v1/hotel/rooms/{roomId}/housekeeping/inspect", { params: { path: { roomId } }, body }));
    },
    async maintenance(status, cursor) {
      const before = decodeHotelCursor(cursor);
      const page = await api.data<Schemas["MaintenancePage"]>(
        client.GET("/api/v1/hotel/maintenance", {
          params: { query: { ...(status ? { status } : {}), ...(before ? { beforeAt: before.at, beforeId: before.id } : {}), take: HOTEL_PAGE_SIZE } },
        }),
      );
      return toPage(page.items, page.nextBeforeAt, page.nextBeforeId);
    },
    createMaintenance: (body) => api.done(client.POST("/api/v1/hotel/maintenance", { body })),
    startMaintenance: (requestId, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/maintenance/{requestId}/start", { params: { path: { requestId } }, body: reason(reasonCode) })),
    resolveMaintenance: (requestId, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/maintenance/{requestId}/resolve", { params: { path: { requestId } }, body: reason(reasonCode) })),
    serviceResources: () => api.data<ServiceResourceView[]>(client.GET("/api/v1/hotel/service-resources")),
    defineServiceResource: (body) => api.done(client.POST("/api/v1/hotel/service-resources", { body })),
    async serviceBookings(resourceId, from, to, cursor) {
      const before = decodeHotelCursor(cursor);
      const page = await api.data<Schemas["ServiceBookingPage"]>(
        client.GET("/api/v1/hotel/service-bookings", {
          params: {
            query: {
              resourceId,
              from,
              to,
              ...(before ? { beforeStart: before.at, beforeId: before.id } : {}),
              take: HOTEL_PAGE_SIZE,
            },
          },
        }),
      );
      return toPage(page.items, page.nextBeforeStart, page.nextBeforeId);
    },
    bookService: (body) => api.done(client.POST("/api/v1/hotel/service-bookings", { body })),
    completeBooking: (bookingId, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/service-bookings/{bookingId}/complete", { params: { path: { bookingId } }, body: reason(reasonCode) })),
    cancelBooking: (bookingId, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/service-bookings/{bookingId}/cancel", { params: { path: { bookingId } }, body: reason(reasonCode) })),
    noShowBooking: (bookingId, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/service-bookings/{bookingId}/no-show", { params: { path: { bookingId } }, body: reason(reasonCode) })),
    updateRoomType: (roomTypeId, body) =>
      api.done(client.POST("/api/v1/hotel/room-types/{roomTypeId}/update", { params: { path: { roomTypeId } }, body })),
    setRoomTypeActive: (roomTypeId, active, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/room-types/{roomTypeId}/active", { params: { path: { roomTypeId } }, body: { active, reasonCode } })),
    updateRoom: (roomId, body) => api.done(client.POST("/api/v1/hotel/rooms/{roomId}/update", { params: { path: { roomId } }, body })),
    setRoomActive: (roomId, active, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/rooms/{roomId}/active", { params: { path: { roomId } }, body: { active, reasonCode } })),
    ratePlans: (roomTypeId) =>
      api.data<RatePlanView[]>(client.GET("/api/v1/hotel/rate-plans", { params: { query: roomTypeId ? { roomTypeId } : {} } })),
    defineRatePlan: (body) => api.done(client.POST("/api/v1/hotel/rate-plans", { body })),
    addRateSeason: (ratePlanId, body) =>
      api.done(client.POST("/api/v1/hotel/rate-plans/{ratePlanId}/seasons", { params: { path: { ratePlanId } }, body })),
    setRatePlanActive: (ratePlanId, active, reasonCode) =>
      api.done(client.POST("/api/v1/hotel/rate-plans/{ratePlanId}/active", { params: { path: { ratePlanId } }, body: { active, reasonCode } })),
    quote: (roomTypeId, ratePlanId, arrival, departure) =>
      api.data<StayQuoteView>(
        client.GET("/api/v1/hotel/quote", {
          params: { query: { roomTypeId, arrival, departure, ...(ratePlanId ? { ratePlanId } : {}) } },
        }),
      ),
    runNightAudit: (body) => api.data<NightAuditView>(client.POST("/api/v1/hotel/night-audits", { body })),
    nightAuditSettings: () => api.data<NightAuditScheduleView>(client.GET("/api/v1/hotel/night-audit-settings")),
    configureNightAudit: (body) => api.done(client.PUT("/api/v1/hotel/night-audit-settings", { body })),
    async nightAudits(cursor) {
      const items = await api.data<NightAuditView[]>(
        client.GET("/api/v1/hotel/night-audits", {
          params: { query: { ...(cursor ? { before: cursor } : {}), take: NIGHT_AUDIT_PAGE_SIZE } },
        }),
      );
      const last = items[items.length - 1];
      return { items, nextCursor: items.length >= NIGHT_AUDIT_PAGE_SIZE && last ? last.businessDate : null };
    },
    async invoices(cursor) {
      const before = decodeHotelCursor(cursor);
      const page = await api.data<Schemas["InvoicePage"]>(
        client.GET("/api/v1/hotel/invoices", {
          params: { query: { ...(before ? { beforeAt: before.at, beforeId: before.id } : {}), take: HOTEL_PAGE_SIZE } },
        }),
      );
      return toPage(page.items, page.nextBeforeAt, page.nextBeforeId);
    },
    invoice: (invoiceId) => api.data<InvoiceView>(client.GET("/api/v1/hotel/invoices/{invoiceId}", { params: { path: { invoiceId } } })),
    issueInvoice: (folioId, body) =>
      api.data<IssuedInvoice>(client.POST("/api/v1/hotel/folios/{folioId}/invoice", { params: { path: { folioId } }, body })),
    issueReceipt: (folioId, entryId, body) =>
      api.data<IssuedInvoice>(
        client.POST("/api/v1/hotel/folios/{folioId}/payments/{entryId}/receipt", { params: { path: { folioId, entryId } }, body }),
      ),
    reservationFolios: (reservationId) =>
      api.data<FolioSummaryView[]>(client.GET("/api/v1/hotel/reservations/{reservationId}/folios", { params: { path: { reservationId } } })),
    openSplitFolio: (reservationId, body) =>
      api.done(client.POST("/api/v1/hotel/reservations/{reservationId}/folios", { params: { path: { reservationId } }, body })),
    transferCharge: (folioId, body) =>
      api.done(client.POST("/api/v1/hotel/folios/{folioId}/transfers", { params: { path: { folioId } }, body })),
    cityLedgerAccounts: () => api.data<CityLedgerAccountView[]>(client.GET("/api/v1/hotel/city-ledger/accounts")),
    cityLedgerAccount: (accountId) =>
      api.data<CityLedgerDetailView>(client.GET("/api/v1/hotel/city-ledger/accounts/{accountId}", { params: { path: { accountId } } })),
    defineCityLedgerAccount: (body) => api.done(client.POST("/api/v1/hotel/city-ledger/accounts", { body })),
    transferToCityLedger: (folioId, body) =>
      api.data<TransferToCityLedgerResult>(client.POST("/api/v1/hotel/folios/{folioId}/city-ledger", { params: { path: { folioId } }, body })),
    settleCityLedger: (accountId, body) =>
      api.data<SettleCityLedgerResult>(
        client.POST("/api/v1/hotel/city-ledger/accounts/{accountId}/settlements", { params: { path: { accountId } }, body }),
      ),
  };
}
