"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { createVaultService } from "../api/vaultService";
import type { VaultKind, VaultOperation } from "../api/types";

export function useVaultStock() {
  return useApiQuery("vault/stock", (api) => createVaultService(api).stock());
}

export function useVaultConsistency() {
  return useApiQuery("vault/consistency", (api) => createVaultService(api).consistency());
}

export function useMyShiftSummary(shiftId: string | null) {
  return useApiQuery(shiftId ? `cage/shifts/${shiftId}` : null, (api) => createVaultService(api).shift(shiftId ?? ""));
}

/** İşlem listesi. `kinds` ekranın gösterdiği türlerdir; tek tür seçilirse sunucu süzer, aksi halde istemci ayıklar. */
export function useVaultOperations(status: string, kinds: readonly VaultKind[], selectedKind: string) {
  const active = selectedKind ? ([selectedKind] as VaultKind[]) : kinds;
  const list = useCursorList<VaultOperation>(`vault/operations?${status}&${active.join(",")}`, (api, cursor) =>
    createVaultService(api).operations({ status: status || undefined, kinds: active, cursor }),
  );
  const items = list.items?.filter((op) => active.includes(op.kind as VaultKind));
  return { ...list, items };
}
