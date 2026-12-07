"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { createTableService } from "../api/tableService";
import type { DropSession, TableOperation } from "../api/tableService";

export function useTables(token: number) {
  return useApiQuery(`tables#${token}`, (api) => createTableService(api).tables());
}

export function useTableStock(token: number) {
  return useApiQuery(`table-ops/stock#${token}`, (api) => createTableService(api).stock());
}

export function useMovements(status: string, token: number) {
  return useCursorList<TableOperation>(`table-ops/movements?${status}#${token}`, (api, cursor) => createTableService(api).movements(status, cursor));
}

export function useDropSessions(token: number) {
  return useCursorList<DropSession>(`table-ops/drop-sessions#${token}`, (api, cursor) => createTableService(api).dropSessions(cursor));
}

export function useDrops(sessionId: string | null, status: string, token: number) {
  return useCursorList<TableOperation>(sessionId ? `table-ops/drops?${sessionId}&${status}#${token}` : null, (api, cursor) =>
    createTableService(api).drops(sessionId, status, cursor),
  );
}

export function useTableWin(from: string, to: string, token: number) {
  return useApiQuery(`floor/table-win?${from}&${to}#${token}`, (api) => createTableService(api).win(from, to));
}
