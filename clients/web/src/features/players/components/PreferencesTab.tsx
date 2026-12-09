"use client";

import { useState } from "react";
import { Can } from "@/shared/access/AccessProvider";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { SelectField, TextField } from "@/shared/ui/form";
import { Loading } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { Preferences } from "../api/preferencesService";
import { SMOKING_OPTIONS, createPreferencesService, emptyToNull } from "../api/preferencesService";
import { usePreferences } from "../hooks/usePreferences";

const SCREEN = "player.preferences";

function PreferencesForm({ playerId, current, onCancel, onDone }: { playerId: string; current: Preferences; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [drink, setDrink] = useState(current.drink ?? "");
  const [table, setTable] = useState(current.table ?? "");
  const [dealer, setDealer] = useState(current.dealer ?? "");
  const [smoking, setSmoking] = useState<string>(current.smoking);
  const [notes, setNotes] = useState(current.notes ?? "");
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (api) =>
        createPreferencesService(api).update(playerId, {
          drink: emptyToNull(drink),
          table: emptyToNull(table),
          dealer: emptyToNull(dealer),
          smoking: smoking as "NoPreference",
          notes: emptyToNull(notes),
          reasonCode,
        })}
    >
      <TextField label={t("prefs.drink")} value={drink} onChange={(e) => setDrink(e.target.value)} maxLength={100} autoComplete="off" />
      <TextField label={t("prefs.table")} value={table} onChange={(e) => setTable(e.target.value)} maxLength={100} autoComplete="off" />
      <TextField label={t("prefs.dealer")} value={dealer} onChange={(e) => setDealer(e.target.value)} maxLength={100} autoComplete="off" />
      <SelectField label={t("prefs.smoking")} value={smoking} onChange={(e) => setSmoking(e.target.value)}>
        {SMOKING_OPTIONS.map((s) => <option key={s} value={s}>{t(`prefs.smoking.${s}`)}</option>)}
      </SelectField>
      <TextField label={t("common.note")} value={notes} onChange={(e) => setNotes(e.target.value)} className="span-all" maxLength={500} autoComplete="off" />
    </OperationForm>
  );
}

/** Oyuncu tercih kartı: içecek, masa, krupiye, sigara ve not (oyuncu detay sayfasında sekme). */
export function PreferencesTab({ playerId }: { playerId: string }) {
  const { t } = useI18n();
  const [token, setToken] = useState(0);
  const [editing, setEditing] = useState(false);
  const prefs = usePreferences(playerId, token);
  const data = prefs.data;
  const dash = (v: string | null | undefined) => v || "—";
  return (
    <div className="panel-pad">
      <ProblemAlert error={prefs.error} />
      <Loading show={prefs.loading && !data} />
      {data ? (
        <>
          <dl className="props">
            {([
              [t("prefs.drink"), dash(data.drink)],
              [t("prefs.table"), dash(data.table)],
              [t("prefs.dealer"), dash(data.dealer)],
              [t("prefs.smoking"), t(`prefs.smoking.${data.smoking as "NoPreference"}`)],
              [t("common.note"), dash(data.notes)],
            ] as const).map(([label, value]) => (
              <div key={label}>
                <dt>{label}</dt>
                <dd>{value}</dd>
              </div>
            ))}
          </dl>
          <Can screen={SCREEN} action="edit">
            <div className="form-actions">
              <Button onClick={() => setEditing(true)}>{t("prefs.edit")}</Button>
            </div>
          </Can>
          <OperationDialog open={editing} title={t("prefs.edit")} onClose={() => setEditing(false)}>
            <PreferencesForm
              playerId={playerId}
              current={data}
              onCancel={() => setEditing(false)}
              onDone={() => {
                setEditing(false);
                setToken((n) => n + 1);
              }}
            />
          </OperationDialog>
        </>
      ) : null}
    </div>
  );
}
