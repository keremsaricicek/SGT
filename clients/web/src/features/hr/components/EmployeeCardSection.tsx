"use client";

import { useState } from "react";
import { Can } from "@/shared/access/AccessProvider";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { TextField } from "@/shared/ui/form";
import { Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { PlayerLookupField } from "@/shared/lookup/PlayerLookupField";
import { ActionButton } from "@/shared/ui/ActionButton";
import { createHrGapService } from "../api/hrGapService";
import { SCREEN_EMPLOYEES } from "./screens";

function AssignCardForm({ employeeId, onCancel, onDone }: { employeeId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [cardNumber, setCardNumber] = useState("");
  return (
    <OperationForm
      submitLabel={t("hr.gap.card.assign")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (cardNumber.trim() ? (api) => createHrGapService(api).assignCard(employeeId, cardNumber.trim(), reasonCode) : null)}
    >
      <TextField label={t("hr.gap.att.card")} value={cardNumber} onChange={(e) => setCardNumber(e.target.value)} autoComplete="off" required />
    </OperationForm>
  );
}

function LinkPlayerForm({ employeeId, onCancel, onDone }: { employeeId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [playerId, setPlayerId] = useState("");
  return (
    <OperationForm
      submitLabel={t("hr.gap.link.link")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (playerId ? (api) => createHrGapService(api).linkPlayer(employeeId, playerId, reasonCode) : null)}
    >
      <p className="info-note span-all">{t("hr.gap.link.hint")}</p>
      <PlayerLookupField value={playerId} onChange={setPlayerId} label={t("hr.gap.link.player")} />
    </OperationForm>
  );
}

/** Personel kartı (ata / iptal) ve oyuncu bağlama: çalışan kartı ekranında. Yetki yoksa düğmeler gizlenir. */
export function EmployeeCardSection({ employeeId, onChanged }: { employeeId: string; onChanged: () => void }) {
  const { t } = useI18n();
  const [dialog, setDialog] = useState<"assign" | "link" | null>(null);
  const close = () => setDialog(null);
  const done = () => { close(); onChanged(); };
  return (
    <Section title={t("hr.gap.card.title")} aside={null}>
      <div className="row-actions">
        <Can screen={SCREEN_EMPLOYEES} action="assign_card">
          <Button size="small" icon="add" onClick={() => setDialog("assign")}>{t("hr.gap.card.assign")}</Button>
          <ActionButton label={t("hr.gap.card.cancel")} call={(rc) => (api) => createHrGapService(api).cancelCard(employeeId, rc)} onDone={onChanged} />
        </Can>
        <Can screen={SCREEN_EMPLOYEES} action="link_player">
          <Button size="small" onClick={() => setDialog("link")}>{t("hr.gap.link.link")}</Button>
          <ActionButton label={t("hr.gap.link.unlink")} call={(rc) => (api) => createHrGapService(api).linkPlayer(employeeId, null, rc)} onDone={onChanged} />
        </Can>
      </div>
      <OperationDialog open={dialog === "assign"} title={t("hr.gap.card.assign")} onClose={close}>
        <AssignCardForm employeeId={employeeId} onCancel={close} onDone={done} />
      </OperationDialog>
      <OperationDialog open={dialog === "link"} title={t("hr.gap.link.link")} onClose={close}>
        <LinkPlayerForm employeeId={employeeId} onCancel={close} onDone={done} />
      </OperationDialog>
    </Section>
  );
}
