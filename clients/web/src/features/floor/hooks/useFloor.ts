"use client";

import { useCallback, useEffect, useState } from "react";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { createFloorService } from "../api/floorService";

export function useFloorTables() {
  return useApiQuery("floor/tables", (api) => createFloorService(api).tables());
}

export function useTableChips(tableId: string, token: number) {
  return useApiQuery(tableId ? `floor/tables/${tableId}/chips#${token}` : null, (api) => createFloorService(api).tableChips(tableId));
}

/** Belirli aralıkla (ms) yenileme sayacı; `enabled` false ise durur. Canlı görünümler sayacı sorgu anahtarına ekler. */
export function useRefreshTicker(enabled: boolean, everyMs: number): [number, () => void] {
  const [tick, setTick] = useState(0);
  useEffect(() => {
    if (!enabled) return;
    const id = window.setInterval(() => setTick((n) => n + 1), everyMs);
    return () => window.clearInterval(id);
  }, [enabled, everyMs]);
  const bump = useCallback(() => setTick((n) => n + 1), []);
  return [tick, bump];
}

const DEVICE_KEY = "sgt.deviceKey";

/**
 * Casino cihaz sırrı (X-Terminal-Key). Yalnızca bu tarayıcı oturumunda (sessionStorage) tutulur; kalıcı depoya,
 * loga ya da URL'ye yazılmaz. Depolama kapalıysa bellekte kalır.
 */
export function useDeviceKey(): [string, (value: string) => void] {
  const [key, setKey] = useState(() => {
    try {
      return window.sessionStorage.getItem(DEVICE_KEY) ?? "";
    } catch {
      return "";
    }
  });
  const update = useCallback((value: string) => {
    setKey(value);
    try {
      if (value) window.sessionStorage.setItem(DEVICE_KEY, value);
      else window.sessionStorage.removeItem(DEVICE_KEY);
    } catch {
      // depolama yok: bellekte kalır
    }
  }, []);
  return [key, update];
}
