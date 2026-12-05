"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { createDevicesService } from "../api/devicesService";

export function useTerminals(token: number) {
  return useApiQuery(`floor/terminals#${token}`, (api) => createDevicesService(api).list());
}
