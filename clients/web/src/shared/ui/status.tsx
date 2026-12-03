"use client";

import { hasKey, useT } from "@/shared/i18n/I18nProvider";
import type { BadgeTone } from "./Badge";
import { Badge } from "./Badge";

const TONES: Record<string, BadgeTone> = {
  Pending: "warning",
  AwaitingApproval: "warning",
  Retryable: "warning",
  Approved: "success",
  Paid: "success",
  Open: "info",
  Settled: "success",
  Applied: "success",
  Rejected: "danger",
  Overdue: "danger",
};

/** Durum rozeti: renk + yerelleştirilmiş metin; sözlükte olmayan durum kodu olduğu gibi yazılır. */
export function StatusBadge({ status }: { status: string }) {
  const t = useT();
  const key = `status.${status}`;
  return <Badge tone={TONES[status] ?? "neutral"}>{hasKey(key) ? t(key) : status}</Badge>;
}

/** İşlem türü (BuyIn, Count …) için yerelleştirilmiş ad; yoksa kodun kendisi. */
export function KindLabel({ kind }: { kind: string }) {
  const t = useT();
  const key = `kind.${kind}`;
  return <>{hasKey(key) ? t(key) : kind}</>;
}
