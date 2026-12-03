"use client";

import { useState } from "react";
import { useT } from "@/shared/i18n/I18nProvider";
import type { ApiCall } from "./OperationForm";
import { OperationForm } from "./OperationForm";
import { SelectField } from "./form";

/** Dört göz kararı formu: onayla ya da reddet + zorunlu gerekçe kodu. İsteyen kişinin kararını sunucu reddeder. */
export function DecisionForm({ onCancel, onDone, decide }: {
  onCancel: () => void;
  onDone: () => void;
  decide: (approve: boolean, reasonCode: string) => ApiCall;
}) {
  const t = useT();
  const [approve, setApprove] = useState("true");
  return (
    <OperationForm submitLabel={t("common.decide")} onCancel={onCancel} onDone={onDone} build={(reasonCode) => decide(approve === "true", reasonCode)}>
      <SelectField label={t("common.decision")} value={approve} onChange={(e) => setApprove(e.target.value)}>
        <option value="true">{t("common.approve")}</option>
        <option value="false">{t("common.reject")}</option>
      </SelectField>
    </OperationForm>
  );
}
