"use client";

import { useCursorList } from "@/shared/hooks/useCursorList";
import type { IncidentFilter, IncidentSummary } from "../api/surveillanceService";
import { createSurveillanceService } from "../api/surveillanceService";

/** Olay listesi (imleçli). `token` değişince ilk sayfa yeniden yüklenir. */
export function useIncidents(filter: IncidentFilter, token: number) {
  return useCursorList<IncidentSummary>(`surveillance/incidents?${JSON.stringify(filter)}#${token}`, (api, cursor) =>
    createSurveillanceService(api).list(filter, cursor),
  );
}
