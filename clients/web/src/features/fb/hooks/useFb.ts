"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { createFbService } from "../api/fbService";
import type { StockMovement, TabSummary } from "../api/types";

export function useOutlets() {
  return useApiQuery("fb/outlets", (api) => createFbService(api).outlets());
}

export function useMenu(activeOnly: boolean) {
  return useApiQuery(`fb/menu?${activeOnly}`, (api) => createFbService(api).menu(activeOnly));
}

export function useStockItems() {
  return useApiQuery("fb/stock/items", (api) => createFbService(api).stockItems());
}

export function useTab(tabId: string) {
  return useApiQuery(`fb/tabs/${tabId}`, (api) => createFbService(api).tab(tabId));
}

export function useRecipe(menuItemId: string | null) {
  return useApiQuery(menuItemId ? `fb/recipes/${menuItemId}` : null, (api) => createFbService(api).recipe(menuItemId ?? ""));
}

export function useTabs(outletId: string, status: string, refreshToken: number) {
  return useCursorList<TabSummary>(`fb/tabs?${outletId}&${status}#${refreshToken}`, (api, cursor) =>
    createFbService(api).tabs({ outletId: outletId || undefined, status: status || undefined, cursor }),
  );
}

export function useMovements(itemId: string) {
  return useCursorList<StockMovement>(`fb/stock/${itemId}/movements`, (api, cursor) => createFbService(api).movements(itemId, cursor));
}
