"use client";

import { useMemo } from "react";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { createSlotService } from "../api/slotService";

/** Makine listesi (tüm sayfalar). Anahtar değişince yeniden yüklenir. */
export function useSlotMachines(token: number) {
  return useApiQuery(`slot/machines#${token}`, (api) => createSlotService(api).listMachines());
}

/** Varlık numarası çözümü: makine kimliği → varlık numarası (UUID yerine ad gösterilir). */
export function useAssetNumbers(machines: readonly { machineId: string; assetNumber: string }[] | undefined): Map<string, string> {
  return useMemo(() => new Map((machines ?? []).map((m) => [m.machineId, m.assetNumber])), [machines]);
}
