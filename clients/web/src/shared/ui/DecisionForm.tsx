"use client";

import { useState } from "react";
import type { ReactNode } from "react";
import { useT } from "@/shared/i18n/I18nProvider";
import type { ApiCall } from "./OperationForm";
import { OperationForm } from "./OperationForm";
import { SelectField } from "./form";

/** Dört göz kararı formu: onayla ya da reddet + zorunlu gerekçe kodu. İsteyen kişinin kararını sunucu reddeder. */
export function DecisionForm({ onCancel, onDone, decide, children }: {
  onCancel: () => void;
  onDone: () => void;
  /** Alanlar geçersizse null döner (ek alan kullanan formlar için). */
  decide: (approve: boolean, reasonCode: string) => ApiCall | null;
  children?: ReactNode;
}) {
  const t = useT();
  const [approve, setApprove] = useState("true");
  return (
    <OperationForm submitLabel={t("common.decide")} onCancel={onCancel} onDone={onDone} build={(reasonCode) => decide(approve === "true", reasonCode)}>
      {children}
      <SelectField label={t("common.decision")} value={approve} onChange={(e) => setApprove(e.target.value)}>
        <option value="true">{t("common.approve")}</option>
        <option value="false">{t("common.reject")}</option>
      </SelectField>
    </OperationForm>
  );
}
