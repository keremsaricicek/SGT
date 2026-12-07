import type { Schemas, SgtApi } from "@/shared/api/client";

export type TableRow = Schemas["TableView"];
export type TableDefineInput = Schemas["DefineTableRequest"];
export type TableUpdateInput = Schemas["UpdateTableRequest"];
export type TableOperation = Schemas["VaultOperationView"];
export type TableOperationPage = Schemas["TableOperationPage"];
export type TableStockLine = Schemas["TableStockLine"];
export type DropSession = Schemas["DropSessionView"];
export type DropSessionPage = Schemas["DropSessionPage"];
export type TableWin = Schemas["TableWinView"];
export type DrawerAmount = Schemas["DrawerAmount"];

export const GAME_TYPES = ["Blackjack", "Roulette", "Poker", "Baccarat", "Other"] as const;
export const PAGE_SIZE = 50;

/** Fill/credit satırında yalnız chip ve plak seçilir (nakit olmaz). */
export const MOVEMENT_INSTRUMENTS = ["Chips", "Plaque"] as const;

export interface TableService {
  tables(): Promise<TableRow[]>;
  define(body: TableDefineInput): Promise<void>;
  update(tableId: string, body: TableUpdateInput): Promise<void>;
  setActive(tableId: string, active: boolean, reasonCode: string): Promise<void>;
  open(tableId: string, openingStock: string | null, reasonCode: string): Promise<void>;
  close(tableId: string, closingStock: string | null, reasonCode: string): Promise<void>;
  win(from: string, to: string): Promise<TableWin[]>;
  stock(): Promise<TableStockLine[]>;
  movements(status: string, cursor: string | null): Promise<TableOperationPage>;
  requestMovement(kind: "fills" | "credits", body: Schemas["TableMovementRequest"]): Promise<void>;
  decideMovement(operationId: string, approve: boolean, reasonCode: string): Promise<void>;
  dropSessions(cursor: string | null): Promise<DropSessionPage>;
  openDropSession(requestId: string, reasonCode: string): Promise<void>;
  closeDropSession(sessionId: string, reasonCode: string): Promise<void>;
  drops(sessionId: string | null, status: string, cursor: string | null): Promise<TableOperationPage>;
  requestDrop(body: Schemas["DropCountRequest"]): Promise<void>;
  requestCorrection(operationId: string, body: Schemas["DropCorrectionRequest"]): Promise<void>;
  decideDrop(operationId: string, approve: boolean, reasonCode: string): Promise<void>;
}

export function createTableService(api: SgtApi): TableService {
  const { client } = api;
  const path = (tableId: string) => ({ params: { path: { tableId } } });
  return {
    tables: () => api.data<TableRow[]>(client.GET("/api/v1/floor/tables")),
    define: (body) => api.done(client.POST("/api/v1/floor/tables", { body })),
    update: (tableId, body) => api.done(client.PUT("/api/v1/floor/tables/{tableId}", { ...path(tableId), body })),
    setActive: (tableId, active, reasonCode) =>
      api.done(
        active
          ? client.POST("/api/v1/floor/tables/{tableId}/activate", { ...path(tableId), body: { reasonCode } })
          : client.POST("/api/v1/floor/tables/{tableId}/deactivate", { ...path(tableId), body: { reasonCode } }),
      ),
    open: (tableId, openingStock, reasonCode) =>
      api.done(client.POST("/api/v1/floor/tables/{tableId}/open", { ...path(tableId), body: { reasonCode, openingStock } })),
    close: (tableId, closingStock, reasonCode) =>
      api.done(client.POST("/api/v1/floor/tables/{tableId}/close", { ...path(tableId), body: { reasonCode, closingStock } })),
    win: (from, to) => api.data<TableWin[]>(client.GET("/api/v1/floor/table-win", { params: { query: { from, to } } })),
    stock: async () => (await api.data<Schemas["TableStockResult"]>(client.GET("/api/v1/table-ops/stock"))).lines,
    movements: (status, cursor) =>
      api.data<TableOperationPage>(
        client.GET("/api/v1/table-ops/movements", { params: { query: { ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: PAGE_SIZE } } }),
      ),
    requestMovement: (kind, body) => api.done(client.POST(kind === "fills" ? "/api/v1/table-ops/fills" : "/api/v1/table-ops/credits", { body })),
    decideMovement: (operationId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/table-ops/movements/{operationId}/decision", { params: { path: { operationId } }, body: { approve, reasonCode } })),
    dropSessions: (cursor) =>
      api.data<DropSessionPage>(client.GET("/api/v1/table-ops/drop-sessions", { params: { query: { ...(cursor ? { cursor } : {}), limit: 30 } } })),
    openDropSession: (requestId, reasonCode) => api.done(client.POST("/api/v1/table-ops/drop-sessions", { body: { requestId, reasonCode } })),
    closeDropSession: (sessionId, reasonCode) =>
      api.done(client.POST("/api/v1/table-ops/drop-sessions/{sessionId}/close", { params: { path: { sessionId } }, body: { reasonCode } })),
    drops: (sessionId, status, cursor) =>
      api.data<TableOperationPage>(
        client.GET("/api/v1/table-ops/drops", {
          params: { query: { ...(sessionId ? { sessionId } : {}), ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: PAGE_SIZE } },
        }),
      ),
    requestDrop: (body) => api.done(client.POST("/api/v1/table-ops/drops", { body })),
    requestCorrection: (operationId, body) =>
      api.done(client.POST("/api/v1/table-ops/drops/{operationId}/corrections", { params: { path: { operationId } }, body })),
    decideDrop: (operationId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/table-ops/drops/{operationId}/decision", { params: { path: { operationId } }, body: { approve, reasonCode } })),
  };
}

/** Pozitif olmayan, sıfır ya da boş girişi null yapar; sıfır dahil geçerli (≥ 0) tutar için ayrı: boş = null (girilmedi). */
export function parseOptionalNonNegative(value: string): string | null | undefined {
  const text = value.trim().replace(",", ".");
  if (text === "") return null;
  return /^\d+(\.\d+)?$/.test(text) ? text : undefined;
}

/** Sıfır dahil negatif olmayan tutar; geçersizse null. */
export function parseNonNegative(value: string): string | null {
  const text = value.trim().replace(",", ".");
  return /^\d+(\.\d+)?$/.test(text) ? text : null;
}
