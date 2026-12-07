"use client";

import { useState } from "react";
import { Can } from "@/shared/access/AccessProvider";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { createGovernanceService } from "../api/governanceService";
import { SCREEN_MAPPING } from "./screens";

/** Varsayılan eşleme: öneri üretir (Pending), ardından farklı bir kullanıcı onaylar. Sonuç sayıları gösterilir. */
export function DefaultMappingActions({ onDone }: { onDone: () => void }) {
  const { t } = useI18n();
  const [note, setNote] = useState<string | null>(null);
  return (
    <>
      <Can screen={SCREEN_MAPPING} action="propose">
        <ActionButton
          label={t("acc.mapping.proposeDefaults")}
          call={(rc) => async (api) => {
            const r = await createGovernanceService(api).proposeDefaults(rc);
            setNote(t("acc.mapping.defaults.proposed", { proposed: String(r.proposed), pending: String(r.pendingProposal) }));
          }}
          onDone={onDone}
        />
      </Can>
      <Can screen={SCREEN_MAPPING} action="approve">
        <ActionButton
          label={t("acc.mapping.approveDefaults")}
          call={(rc) => async (api) => {
            const r = await createGovernanceService(api).approveDefaults(rc);
            setNote(t("acc.mapping.defaults.approved", { approved: String(r.approved), skipped: String(Number(r.skippedSameUser) + Number(r.skippedOther)) }));
          }}
          onDone={onDone}
        />
      </Can>
      {note ? <span className="notice">{note}</span> : null}
    </>
  );
}
