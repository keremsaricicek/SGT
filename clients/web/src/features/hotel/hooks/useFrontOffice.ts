"use client";

import type { Schemas } from "@/shared/api/client";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { createHotelFrontOfficeService } from "../api/hotelFrontOfficeService";
import type { HousekeepingTaskFilter, HousekeepingTaskView } from "../api/hotelFrontOfficeService";

export function useGroupBlocks() {
  return useApiQuery("hotel/group-blocks", (api) => createHotelFrontOfficeService(api).groupBlocks());
}

export function usePackages() {
  return useApiQuery("hotel/packages", (api) => createHotelFrontOfficeService(api).packages());
}

export function useReservationKeys(reservationId: string, refreshToken: number) {
  return useApiQuery(`hotel/reservations/${reservationId}/keys#${refreshToken}`, (api) =>
    createHotelFrontOfficeService(api).reservationKeys(reservationId),
  );
}

export function useReservationExtras(reservationId: string, refreshToken: number) {
  return useApiQuery(`hotel/reservations/${reservationId}/extras#${refreshToken}`, (api) =>
    createHotelFrontOfficeService(api).extras(reservationId),
  );
}

export function useRoomStatus(roomTypeId: string, refreshToken: number) {
  return useApiQuery(`hotel/room-status?${roomTypeId}#${refreshToken}`, (api) =>
    createHotelFrontOfficeService(api).roomStatus(roomTypeId || undefined),
  );
}

export function useHousekeepingTasks(filter: HousekeepingTaskFilter, refreshToken: number) {
  const key = `hotel/housekeeping/tasks?${JSON.stringify(filter)}#${refreshToken}`;
  return useCursorList<HousekeepingTaskView>(key, (api, cursor) => createHotelFrontOfficeService(api).housekeepingTasks(filter, cursor));
}

export function useDepartures(date: string, refreshToken: number) {
  return useApiQuery(`hotel/departures?${date}#${refreshToken}`, (api) => createHotelFrontOfficeService(api).departures(date));
}

/** Kullanıcı kimliği → görünen ad (ilk sayfa personel); görev listesinde kimlik yerine ad gösterilir. */
export function useUserNames() {
  return useApiQuery("identity/users/lookup-names", async (api) => {
    const page = await api.data<Schemas["UserLookupPage"]>(api.client.GET("/api/v1/identity/users/lookup", { params: { query: { take: 100 } } }));
    return new Map(page.items.map((u) => [u.userId, u.displayName] as const));
  });
}
