import type { SgtApi } from "@/shared/api/client";
import type { ApprovalInboxItem } from "@/shared/approvals/approvalsService";
import { findPendingItem } from "@/shared/approvals/approvalsService";
import { createTitoService } from "./titoService";
import type { TitoStatusCode, TitoTicket } from "./titoService";

export type DecisionKind = "void" | "redeem";

/** Karar uçları (onay kutusunda kullanılan DecisionPath şablonları). */
export const DECISION_PATHS: Readonly<Record<DecisionKind, string>> = {
  void: "/api/v1/slot/tito/{id}/void-decision",
  redeem: "/api/v1/slot/tito/{id}/redeem-decision",
};

const TICKET_STATUS: Readonly<Record<DecisionKind, TitoStatusCode>> = { void: "VoidPending", redeem: "RedeemApproval" };

export type DecisionLookup =
  | { readonly state: "decidable"; readonly item: ApprovalInboxItem; readonly ticket: TitoTicket | null }
  | { readonly state: "notPending" }
  | { readonly state: "ownRequest" };

/**
 * Karar penceresi açılmadan önce talep sunucudan kimlikle doğrulanır: bekleyen ve karar verilebilir olmalı.
 * Tutar ve talep zamanı onay kutusu kaydından, doğrulama no ve varlık bilgisi bilet listesinden gelir
 * (bilet listesi için slot.tito:view gerekir; yoksa yalnız onay kaydı gösterilir).
 */
export async function lookupDecision(api: SgtApi, kind: DecisionKind, ticketId: string): Promise<DecisionLookup> {
  const item = await findPendingItem(api, "Slot", ticketId, DECISION_PATHS[kind]);
  if (!item) return { state: "notPending" };
  if (!item.canDecide) return { state: "ownRequest" };
  let ticket: TitoTicket | null = null;
  try {
    const tickets = await createTitoService(api).list(TICKET_STATUS[kind]);
    ticket = tickets.find((candidate) => candidate.ticketId === ticketId) ?? null;
  } catch {
    // Bilet listesi okunamadıysa ayrıntı eksik kalır; karar yine sunucuda denetlenir.
    ticket = null;
  }
  return { state: "decidable", item, ticket };
}
