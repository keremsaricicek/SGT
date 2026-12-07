"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { createHotelService } from "../api/hotelService";
import type { ReservationFilter, ReservationItem, MaintenanceView, ServiceBookingView, NightAuditView, InvoiceSummaryView } from "../api/hotelService";

export function useRoomTypes() {
  return useApiQuery("hotel/room-types", (api) => createHotelService(api).roomTypes());
}

export function useRooms(roomTypeId?: string) {
  return useApiQuery(`hotel/rooms?${roomTypeId ?? ""}`, (api) => createHotelService(api).rooms(roomTypeId));
}

export function useGuests(term: string) {
  return useApiQuery(term.trim().length >= 2 ? `hotel/guests?${term.trim()}` : null, (api) => createHotelService(api).guests(term.trim()));
}

export function useGuest(guestId: string) {
  return useApiQuery(`hotel/guests/${guestId}`, (api) => createHotelService(api).guest(guestId));
}

export function useReservation(reservationId: string) {
  return useApiQuery(`hotel/reservations/${reservationId}`, (api) => createHotelService(api).reservation(reservationId));
}

export function useFolio(folioId: string) {
  return useApiQuery(`hotel/folios/${folioId}`, (api) => createHotelService(api).folio(folioId));
}

export function useReservations(filter: ReservationFilter, refreshToken: number) {
  const key = `hotel/reservations?${JSON.stringify(filter)}#${refreshToken}`;
  return useCursorList<ReservationItem>(key, (api, cursor) => createHotelService(api).reservations(filter, cursor));
}

export function useMaintenance(status: string, refreshToken: number) {
  return useCursorList<MaintenanceView>(`hotel/maintenance?${status}#${refreshToken}`, (api, cursor) =>
    createHotelService(api).maintenance(status, cursor),
  );
}

export function useServiceResources() {
  return useApiQuery("hotel/service-resources", (api) => createHotelService(api).serviceResources());
}

export function useServiceBookings(resourceId: string, from: string, to: string, refreshToken: number) {
  const key = resourceId ? `hotel/service-bookings?${resourceId}&${from}&${to}#${refreshToken}` : null;
  return useCursorList<ServiceBookingView>(key, (api, cursor) =>
    createHotelService(api).serviceBookings(resourceId, from, to, cursor),
  );
}

export function useRatePlans(roomTypeId?: string) {
  return useApiQuery(`hotel/rate-plans?${roomTypeId ?? ""}`, (api) => createHotelService(api).ratePlans(roomTypeId));
}

export function useReservationFolios(reservationId: string) {
  return useApiQuery(`hotel/reservations/${reservationId}/folios`, (api) => createHotelService(api).reservationFolios(reservationId));
}

export function useCityLedgerAccounts() {
  return useApiQuery("hotel/city-ledger/accounts", (api) => createHotelService(api).cityLedgerAccounts());
}

export function useCityLedgerAccount(accountId: string) {
  return useApiQuery(`hotel/city-ledger/accounts/${accountId}`, (api) => createHotelService(api).cityLedgerAccount(accountId));
}

export function useInvoice(invoiceId: string) {
  return useApiQuery(`hotel/invoices/${invoiceId}`, (api) => createHotelService(api).invoice(invoiceId));
}

export function useNightAudits(refreshToken: number) {
  return useCursorList<NightAuditView>(`hotel/night-audits#${refreshToken}`, (api, cursor) => createHotelService(api).nightAudits(cursor));
}

export function useInvoices(refreshToken: number) {
  return useCursorList<InvoiceSummaryView>(`hotel/invoices#${refreshToken}`, (api, cursor) => createHotelService(api).invoices(cursor));
}
