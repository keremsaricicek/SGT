import type { SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";
import type {
  MenuItem,
  MovementPage,
  Outlet,
  PaymentInput,
  Recipe,
  RecipeLine,
  StockItem,
  StockMovement,
  Tab,
  TabSummary,
} from "./types";
import type { Schemas } from "@/shared/api/client";

export const FB_PAGE_SIZE = 50;
const CURSOR_SEPARATOR = "|";

/** Adisyon ve hareket listeleri (beforeAt, beforeId) çiftiyle sayfalanır; ortak imleç yardımcısı için tek metne çevrilir. */
export function encodeTabCursor(beforeAt: string, beforeId: string): string {
  return `${beforeAt}${CURSOR_SEPARATOR}${beforeId}`;
}

export function decodeTabCursor(cursor: string | null | undefined): { beforeAt: string; beforeId: string } | null {
  if (!cursor) return null;
  const index = cursor.lastIndexOf(CURSOR_SEPARATOR);
  if (index <= 0) return null;
  return { beforeAt: cursor.slice(0, index), beforeId: cursor.slice(index + 1) };
}

function toCursorPage<T>(items: readonly T[], at: string | null | undefined, id: string | null | undefined): CursorPage<T> {
  return { items, nextCursor: at && id ? encodeTabCursor(at, id) : null };
}

export interface TabFilter {
  readonly outletId?: string;
  readonly status?: string;
  readonly cursor?: string | null;
}

/** F&B: satış yeri, menü, adisyon, stok ve reçete uçları. */
export interface FbService {
  outlets(): Promise<Outlet[]>;
  defineOutlet(body: Schemas["DefineOutletRequest"]): Promise<void>;
  menu(activeOnly: boolean): Promise<MenuItem[]>;
  defineMenuItem(body: Schemas["DefineMenuItemRequest"]): Promise<void>;
  changePrice(itemId: string, body: Schemas["ChangePriceRequest"]): Promise<void>;
  setActive(itemId: string, active: boolean, reasonCode: string): Promise<void>;
  tabs(filter: TabFilter): Promise<CursorPage<TabSummary>>;
  tab(tabId: string): Promise<Tab>;
  openTab(body: Schemas["OpenTabRequest"]): Promise<void>;
  addLine(tabId: string, body: Schemas["AddLineRequest"]): Promise<void>;
  requestVoid(tabId: string, body: Schemas["VoidLineRequest"]): Promise<void>;
  decideVoid(tabId: string, requestId: string, approve: boolean, reasonCode: string): Promise<void>;
  assignPlace(tabId: string, place: string, reasonCode: string): Promise<void>;
  closeTab(tabId: string, payments: PaymentInput[], reasonCode: string): Promise<void>;
  stockItems(): Promise<StockItem[]>;
  defineStockItem(body: Schemas["DefineStockItemRequest"]): Promise<void>;
  movements(itemId: string, cursor: string | null): Promise<CursorPage<StockMovement>>;
  receive(body: Schemas["ReceiveStockRequest"]): Promise<void>;
  count(body: Schemas["CountStockRequest"]): Promise<void>;
  waste(body: Schemas["WasteStockRequest"]): Promise<void>;
  /** Reçete tanımlı değilse null (204). */
  recipe(menuItemId: string): Promise<Recipe | null>;
  saveRecipe(menuItemId: string, lines: RecipeLine[], reasonCode: string): Promise<void>;
}

export function createFbService(api: SgtApi): FbService {
  const { client } = api;
  return {
    outlets: () => api.data<Outlet[]>(client.GET("/api/v1/fb/outlets")),
    defineOutlet: (body) => api.done(client.POST("/api/v1/fb/outlets", { body })),
    menu: (activeOnly) => api.data<MenuItem[]>(client.GET("/api/v1/fb/menu", { params: { query: { activeOnly } } })),
    defineMenuItem: (body) => api.done(client.POST("/api/v1/fb/menu", { body })),
    changePrice: (itemId, body) => api.done(client.POST("/api/v1/fb/menu/{itemId}/price", { params: { path: { itemId } }, body })),
    setActive: (itemId, active, reasonCode) =>
      api.done(client.POST("/api/v1/fb/menu/{itemId}/active", { params: { path: { itemId } }, body: { active, reasonCode } })),
    async tabs({ outletId, status, cursor }) {
      const before = decodeTabCursor(cursor);
      const page = await api.data<Schemas["TabPage"]>(
        client.GET("/api/v1/fb/tabs", {
          params: {
            query: {
              ...(outletId ? { outletId } : {}),
              ...(status ? { status } : {}),
              ...(before ?? {}),
              take: FB_PAGE_SIZE,
            },
          },
        }),
      );
      return toCursorPage(page.items, page.nextBeforeAt, page.nextBeforeId);
    },
    tab: (tabId) => api.data<Tab>(client.GET("/api/v1/fb/tabs/{tabId}", { params: { path: { tabId } } })),
    openTab: (body) => api.done(client.POST("/api/v1/fb/tabs", { body })),
    addLine: (tabId, body) => api.done(client.POST("/api/v1/fb/tabs/{tabId}/lines", { params: { path: { tabId } }, body })),
    requestVoid: (tabId, body) => api.done(client.POST("/api/v1/fb/tabs/{tabId}/voids", { params: { path: { tabId } }, body })),
    decideVoid: (tabId, requestId, approve, reasonCode) =>
      api.done(
        client.POST("/api/v1/fb/tabs/{tabId}/voids/{requestId}/decision", { params: { path: { tabId, requestId } }, body: { approve, reasonCode } }),
      ),
    assignPlace: (tabId, place, reasonCode) =>
      api.done(client.POST("/api/v1/fb/tabs/{tabId}/place", { params: { path: { tabId } }, body: { place, reasonCode } })),
    closeTab: (tabId, payments, reasonCode) =>
      api.done(client.POST("/api/v1/fb/tabs/{tabId}/close", { params: { path: { tabId } }, body: { payments, reasonCode } })),
    stockItems: () => api.data<StockItem[]>(client.GET("/api/v1/fb/stock/items")),
    defineStockItem: (body) => api.done(client.POST("/api/v1/fb/stock/items", { body })),
    async movements(itemId, cursor) {
      const before = decodeTabCursor(cursor);
      const page = await api.data<MovementPage>(
        client.GET("/api/v1/fb/stock/items/{itemId}/movements", { params: { path: { itemId }, query: { ...(before ?? {}), take: FB_PAGE_SIZE } } }),
      );
      return toCursorPage(page.items, page.nextBeforeAt, page.nextBeforeId);
    },
    receive: (body) => api.done(client.POST("/api/v1/fb/stock/receipts", { body })),
    count: (body) => api.done(client.POST("/api/v1/fb/stock/counts", { body })),
    waste: (body) => api.done(client.POST("/api/v1/fb/stock/waste", { body })),
    async recipe(menuItemId) {
      const result = await client.GET("/api/v1/fb/recipes/{menuItemId}", { params: { path: { menuItemId } } });
      if (result.response.status === 204) return null;
      return api.data<Recipe>(Promise.resolve(result));
    },
    saveRecipe: (menuItemId, lines, reasonCode) =>
      api.done(client.PUT("/api/v1/fb/recipes/{menuItemId}", { params: { path: { menuItemId } }, body: { lines, reasonCode } })),
  };
}
