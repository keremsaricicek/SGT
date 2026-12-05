"use client";

import { useCursorList } from "@/shared/hooks/useCursorList";
import type { CryptoPurchase, Marker } from "../api/markersService";
import { createCryptoService, createMarkersService } from "../api/markersService";

export function useMarkers(status: string, token: number) {
  return useCursorList<Marker>(`markers?${status}#${token}`, (api, cursor) =>
    createMarkersService(api).list({ status: status || undefined, cursor }),
  );
}

export function useCryptoPurchases(status: string, token: number) {
  return useCursorList<CryptoPurchase>(`crypto-purchases?${status}#${token}`, (api, cursor) =>
    createCryptoService(api).list({ status: status || undefined, cursor }),
  );
}
