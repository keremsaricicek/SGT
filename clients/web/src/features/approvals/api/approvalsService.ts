import type { SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";

/**
 * Ortak onay kutusu satırı (GET /api/v1/approvals/pending). Sözleşmede yanıt şeması tanımlı değildir
 * (ucun yanıtı BuildingBlocks ApprovalInboxPage; şema eklenmesi sunucu işi), bu yüzden tip burada elle tanımlanır.
 */
export interface ApprovalInboxItem {
  readonly module: string;
  readonly kind: string;
  readonly id: string;
  readonly summary: string;
  readonly requestedAt: string;
  readonly currency: string | null;
  readonly amount: number | string | null;
  readonly decisionPath: string;
  readonly approvePermission: string;
  /** Çağıran kullanıcı karar verebilir mi (yetki var ve talebi kendisi açmamış). */
  readonly canDecide: boolean;
}

export interface ApprovalInboxPageBody {
  readonly items: readonly ApprovalInboxItem[];
  readonly nextCursor: string | null;
  readonly unavailableModules: readonly string[];
}

export const APPROVAL_MODULES = ["Finance", "Slot"] as const;

export function createApprovalsService(api: SgtApi) {
  const { client } = api;
  return {
    async page(module: string | null, cursor: string | null): Promise<CursorPage<ApprovalInboxItem> & { unavailableModules: readonly string[] }> {
      const body = await api.data<ApprovalInboxPageBody>(
        client.GET("/api/v1/approvals/pending", {
          params: { query: { module: module ?? undefined, cursor: cursor ?? undefined, limit: 50 } },
        }),
      );
      return { items: body.items, nextCursor: body.nextCursor, unavailableModules: body.unavailableModules };
    },
  };
}
