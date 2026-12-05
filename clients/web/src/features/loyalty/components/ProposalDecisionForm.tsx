"use client";

import { useState } from "react";
import type { SgtApi } from "@/shared/api/client";
import { formatDateTime } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { ApiCall } from "@/shared/ui/OperationForm";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField } from "@/shared/ui/form";
import type { PendingProposal } from "../api/loyaltyService";

/**
 * Bekleyen öneri/talep seçilerek karar: kimlik elle yazılmaz. Liste sunucudan gelir (yalnız Pending);
 * bu oturumda az önce önerilen varsa başta seçili gelir (kendi önerisine karar vermeyi sunucu zaten reddeder).
 */
export function ProposalDecisionForm({ lastProposalId, onCancel, onDone, decide, loadPending, label }: {
  lastProposalId: string;
  label?: string;
  onCancel: () => void;
  onDone: () => void;
  decide: (proposalId: string, approve: boolean, reasonCode: string) => ApiCall;
  loadPending: (api: SgtApi) => Promise<PendingProposal[]>;
}) {
  const { t, locale } = useI18n();
  const pending = useApiQuery("loyalty/pending-proposals", loadPending);
  const [chosen, setChosen] = useState("");
  const items = pending.data ?? [];
  const proposalId = chosen || (items.some((p) => p.id === lastProposalId) ? lastProposalId : (items[0]?.id ?? ""));
  return (
    <DecisionForm onCancel={onCancel} onDone={onDone} decide={(approve, reasonCode) => (proposalId ? decide(proposalId, approve, reasonCode) : null)}>
      <SelectField label={label ?? t("loyalty.proposalId")} value={proposalId} onChange={(e) => setChosen(e.target.value)} required className="span-all">
        {items.length === 0 ? <option value="">{pending.loading ? t("app.loading") : t("loyalty.noPending")}</option> : null}
        {items.map((p) => (
          <option key={p.id} value={p.id}>
            {formatDateTime(locale, p.requestedAt)} · {p.summary}
          </option>
        ))}
      </SelectField>
    </DecisionForm>
  );
}
