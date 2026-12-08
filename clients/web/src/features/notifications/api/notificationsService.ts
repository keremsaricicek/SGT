import type { Schemas, SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";

export type NotificationView = Schemas["NotificationView"];
export type AnnounceInput = Schemas["AnnounceRequest"];

const PAGE_SIZE = 20;

interface NotificationCursor {
  readonly beforeAt: string;
  readonly beforeId: string;
}

function decodeCursor(cursor: string | null): NotificationCursor | null {
  if (!cursor) return null;
  try {
    const value = JSON.parse(cursor) as Partial<NotificationCursor>;
    return typeof value.beforeAt === "string" && typeof value.beforeId === "string" ? { beforeAt: value.beforeAt, beforeId: value.beforeId } : null;
  } catch {
    return null;
  }
}

/** Uygulama içi bildirimler (Spec 076): liste, okunmamış sayısı, okundu, hepsini okundu, duyuru. */
export interface NotificationsService {
  list(cursor: string | null): Promise<CursorPage<NotificationView>>;
  unreadCount(): Promise<number>;
  markRead(notificationId: string): Promise<void>;
  markAllRead(): Promise<number>;
  announce(body: AnnounceInput): Promise<void>;
}

export function createNotificationsService(api: SgtApi): NotificationsService {
  const { client } = api;
  return {
    async list(cursor) {
      const before = decodeCursor(cursor);
      const page = await api.data<Schemas["NotificationPage"]>(
        client.GET("/api/v1/notifications", { params: { query: { ...(before ?? {}), take: PAGE_SIZE } } }),
      );
      const next = page.nextBeforeAt && page.nextBeforeId ? JSON.stringify({ beforeAt: page.nextBeforeAt, beforeId: page.nextBeforeId }) : null;
      return { items: page.items, nextCursor: next };
    },
    async unreadCount() {
      return Number((await api.data<Schemas["UnreadCountResponse"]>(client.GET("/api/v1/notifications/unread-count"))).count);
    },
    markRead: (notificationId) =>
      api.done(client.POST("/api/v1/notifications/{notificationId}/read", { params: { path: { notificationId } } })),
    async markAllRead() {
      return Number((await api.data<Schemas["MarkedCount"]>(client.POST("/api/v1/notifications/read-all"))).count);
    },
    announce: (body) => api.done(client.POST("/api/v1/notifications/announcements", { body })),
  };
}
