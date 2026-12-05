"use client";

import { useState } from "react";
import { useT } from "@/shared/i18n/I18nProvider";
import type { ApiCall } from "@/shared/ui/OperationForm";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { TextField } from "@/shared/ui/form";

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Öneri kimliğiyle karar: öneriyi ikinci kişi, öneren kişinin ilettiği (ya da bu oturumda önerilen) kimlikle onaylar/reddeder. */
export function ProposalDecisionForm({ lastProposalId, onCancel, onDone, decide, label }: {
  lastProposalId: string;
  label?: string;
  onCancel: () => void;
  onDone: () => void;
  decide: (proposalId: string, approve: boolean, reasonCode: string) => ApiCall;
}) {
  const t = useT();
  const [proposalId, setProposalId] = useState(lastProposalId);
  return (
    <DecisionForm
      onCancel={onCancel}
      onDone={onDone}
      decide={(approve, reasonCode) => (GUID.test(proposalId.trim()) ? decide(proposalId.trim(), approve, reasonCode) : null)}
    >
      <TextField label={label ?? t("loyalty.proposalId")} value={proposalId} onChange={(e) => setProposalId(e.target.value)} required className="span-all" autoComplete="off" />
    </DecisionForm>
  );
}
