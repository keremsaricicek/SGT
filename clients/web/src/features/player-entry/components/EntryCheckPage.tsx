"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { EntryResult } from "../api/playerEntryService";
import { createPlayerEntryService } from "../api/playerEntryService";
import { useEntrySettings } from "../hooks/usePlayerEntry";

const SCREEN = "player.entry";

function CheckForm({ onCancel, onDone }: { onCancel: () => void; onDone: (result: EntryResult | undefined) => void }) {
  const { t } = useI18n();
  const [cardNumber, setCardNumber] = useState("");
  const [device, setDevice] = useState(false);
  return (
    <OperationForm
      submitLabel={t("entry.check")}
      onCancel={onCancel}
      onDone={(result) => onDone(result as EntryResult | undefined)}
      build={(reasonCode) => {
        if (!device && !cardNumber.trim()) return null;
        return (api) => createPlayerEntryService(api).check({ cardNumber: device ? null : cardNumber.trim(), readFromDevice: device, reasonCode });
      }}
    >
      <TextField label={t("players.card.number")} value={cardNumber} onChange={(e) => setCardNumber(e.target.value)} disabled={device} autoComplete="off" autoFocus />
      <label className="check">
        <input type="checkbox" checked={device} onChange={(e) => setDevice(e.target.checked)} />
        {t("entry.readFromDevice")}
      </label>
    </OperationForm>
  );
}

function AgeForm({ current, onCancel, onDone }: { current: number; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [age, setAge] = useState(String(current));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = Number(age);
        return Number.isInteger(value) && value >= 18 && value <= 99 ? (api) => createPlayerEntryService(api).setMinimumAge(value, reasonCode) : null;
      }}
    >
      <TextField label={t("entry.minimumAge")} type="number" min={18} max={99} value={age} onChange={(e) => setAge(e.target.value)} required />
    </OperationForm>
  );
}

function decisionTone(decision: string) {
  return decision === "Allowed" ? "success" : decision === "AllowedWithWarning" ? "warning" : "danger";
}

function EntryContent() {
  const { t } = useI18n();
  const [dialog, setDialog] = useState<"check" | "age" | null>(null);
  const [token, setToken] = useState(0);
  const [result, setResult] = useState<EntryResult | null>(null);
  const settings = useEntrySettings(token);
  const close = () => setDialog(null);
  const name = result?.firstName || result?.lastName ? `${result?.lastName ?? ""} ${result?.firstName ?? ""}`.trim() : "—";

  return (
    <Page
      title={t("entry.title")}
      meta={settings.data ? `${t("entry.minimumAge")}: ${settings.data.minimumAge}` : null}
      actions={
        <>
          <Can screen={SCREEN} action="check">
            <Button variant="primary" icon="entry" onClick={() => setDialog("check")}>{t("entry.check")}</Button>
          </Can>
          <Can screen={SCREEN} action="configure">
            <Button icon="settings" disabled={!settings.data} onClick={() => setDialog("age")}>{t("entry.configure")}</Button>
          </Can>
        </>
      }
    >
      <ProblemAlert error={settings.error} />
      {result ? (
        <Section title={t("entry.result")}>
          <p>
            <Badge tone={decisionTone(result.decision)}>{t(`entry.decision.${result.decision as "Allowed"}`)}</Badge>
            {result.denyReason ? <> {t(`entry.deny.${result.denyReason as "Restricted"}`)}</> : null}
          </p>
          <dl className="props">
            <div><dt>{t("players.number")}</dt><dd>{result.playerNumber ?? "—"}</dd></div>
            <div><dt>{t("common.player")}</dt><dd>{name}</dd></div>
            <div><dt>{t("entry.warnings")}</dt><dd>{result.warnings.length > 0 ? result.warnings.join(", ") : "—"}</dd></div>
          </dl>
        </Section>
      ) : (
        <p className="notice">{t("entry.intro")}</p>
      )}
      <OperationDialog open={dialog !== null} title={dialog === "check" ? t("entry.check") : t("entry.configure")} onClose={close}>
        {dialog === "check" ? (
          <CheckForm
            onCancel={close}
            onDone={(r) => {
              setResult(r ?? null);
              close();
            }}
          />
        ) : null}
        {dialog === "age" && settings.data ? (
          <AgeForm
            current={settings.data.minimumAge as number}
            onCancel={close}
            onDone={() => {
              close();
              setToken((n) => n + 1);
            }}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function EntryCheckPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <EntryContent />
    </ScreenGuard>
  );
}
