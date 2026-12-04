"use client";

import { useCallback, useState } from "react";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { createFloorService } from "../api/floorService";

export function useFloorTables() {
  return useApiQuery("floor/tables", (api) => createFloorService(api).tables());
}

export function useTableChips(tableId: string, token: number) {
  return useApiQuery(tableId ? `floor/tables/${tableId}/chips#${token}` : null, (api) => createFloorService(api).tableChips(tableId));
}

export { useRefreshTicker } from "@/shared/hooks/useRefreshTicker";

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
