import type { MessageKey } from "@/shared/i18n/tr";
import { routes } from "@/shared/navigation/routes";

/** Karar ucu (sunucudaki DecisionPath şablonu) → kararın verildiği web ekranı ve tür adı. Ekran yoksa href null. */
export interface DecisionTarget {
  readonly kind: MessageKey | null;
  readonly href: string | null;
}

const TARGETS: Readonly<Record<string, DecisionTarget>> = {
  "/api/v1/cage/adjustments/{id}/decision": { kind: "approvals.kind.cageAdjustment", href: null },
  "/api/v1/crypto-purchases/{id}/decision": { kind: "approvals.kind.cryptoPurchase", href: routes.crypto },
  "/api/v1/markers/{id}/decision": { kind: "approvals.kind.marker", href: routes.markers },
  "/api/v1/settings/finance/proposals/{id}/decision": { kind: "approvals.kind.facilityProposal", href: routes.facilitySettings },
  "/api/v1/player-accounts/discounts/{id}/decision": { kind: "approvals.kind.discount", href: routes.accounts },
  "/api/v1/player-accounts/chip-adjustments/{id}/decision": { kind: "approvals.kind.chipAdjust", href: routes.accounts },
  "/api/v1/vault/external/{id}/decision": { kind: "approvals.kind.vaultExternal", href: routes.vault },
  "/api/v1/vault/transfers/{id}/decision": { kind: "approvals.kind.vaultTransfer", href: routes.drawerTransfer },
  "/api/v1/vault/counts/{id}/decision": { kind: "approvals.kind.vaultCount", href: routes.vault },
  "/api/v1/table-ops/movements/{id}/decision": { kind: "approvals.kind.tableFill", href: routes.tableFill },
  "/api/v1/table-ops/drops/{id}/decision": { kind: "approvals.kind.tableDrop", href: routes.tableDrop },
  "/api/v1/slot/handpays/{id}/decide": { kind: "approvals.kind.handpay", href: routes.slotJackpot },
  "/api/v1/slot/drop-count-reversals/{id}/decide": { kind: "approvals.kind.dropReversal", href: routes.slotDropCount },
  "/api/v1/slot/state-corrections/{id}/decide": { kind: "approvals.kind.stateCorrection", href: routes.slotCorrections },
  "/api/v1/slot/tito/{id}/redeem-decision": { kind: "approvals.kind.titoRedeem", href: routes.cageTito },
  "/api/v1/slot/tito/{id}/void-decision": { kind: "approvals.kind.titoVoid", href: routes.slotTito },
};

export function decisionTarget(decisionPath: string): DecisionTarget {
  return TARGETS[decisionPath] ?? { kind: null, href: null };
}

const GUID_TEXT = /[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/gi;

/** Özet metninden kimlikler çıkarılır (kimlik ekranda gösterilmez). */
export function safeSummary(summary: string): string {
  return summary.replace(GUID_TEXT, "—");
}

/** Karar penceresine geçiş adresi: hedef ekran + talep kimliği (yalnızca adres çubuğunda, ekranda değil). */
export function decisionHref(target: DecisionTarget, id: string, summary: string): string | null {
  if (!target.href) return null;
  return `${target.href}?karar=${encodeURIComponent(id)}&ozet=${encodeURIComponent(safeSummary(summary))}`;
}
