"use client";

import { useState } from "react";
import { newRequestId } from "@/shared/format/decimal";
import { localInputToIso } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useApiMutation } from "@/shared/hooks/useApiMutation";
import { ActionForm } from "@/shared/ui/ActionForm";
import { TextField } from "@/shared/ui/form";
import { OperationForm } from "@/shared/ui/OperationForm";
import { Button } from "@/shared/ui/Button";
import { createSlotService } from "../api/slotService";
import type { SlotImportReport, SlotMachine } from "../api/slotService";
import { CSV_MAX_ROWS, hasNonZeroDelta, parseGamesDelta, parseGamesPlayed, parseMeterAmount, parseMeterDelta, previewCsv, toLocalInputValue } from "../api/slotRules";
import { MachineSelectField } from "./MachineSelectField";

/** Tek okuma (slot.meters:enter). Referans form açılışında üretilir; aynı içerik tekrarında sunucu sonucu yeniden kullanır. */
export function ReadingForm({
  machines,
  presetMachineId,
  onCancel,
  onDone,
}: {
  machines: readonly SlotMachine[] | undefined;
  presetMachineId: string;
  onCancel: () => void;
  onDone: () => void;
}) {
  const { t } = useI18n();
  const [machineId, setMachineId] = useState(presetMachineId);
  const [readAt, setReadAt] = useState(() => toLocalInputValue(new Date()));
  const [coinIn, setCoinIn] = useState("");
  const [coinOut, setCoinOut] = useState("");
  const [jackpot, setJackpot] = useState("0");
  const [games, setGames] = useState("");
  const [drop, setDrop] = useState("");
  const [isReset, setIsReset] = useState(false);
  const [note, setNote] = useState("");
  const [reference] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("slot.reading.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const machine = (machines ?? []).find((m) => m.machineId === machineId);
        const readIso = localInputToIso(readAt);
        const coinInValue = parseMeterAmount(coinIn);
        const coinOutValue = parseMeterAmount(coinOut);
        const jackpotValue = parseMeterAmount(jackpot);
        const gamesValue = parseGamesPlayed(games);
        const dropValue = drop.trim() === "" ? null : parseMeterAmount(drop);
        if (!machine || !readIso || coinInValue === null || coinOutValue === null || jackpotValue === null || gamesValue === null) return null;
        if (drop.trim() !== "" && dropValue === null) return null;
        return (api) =>
          createSlotService(api).enterReading(
            {
              assetNumber: machine.assetNumber,
              readAt: readIso,
              coinIn: coinInValue,
              coinOut: coinOutValue,
              jackpot: jackpotValue,
              gamesPlayed: gamesValue,
              drop: dropValue,
              isReset,
              note: note.trim() === "" ? null : note.trim(),
              reference,
            },
            reasonCode,
          );
      }}
    >
      <MachineSelectField machines={machines} value={machineId} onChange={setMachineId} required />
      <TextField label={t("slot.field.readAt")} type="datetime-local" value={readAt} onChange={(e) => setReadAt(e.target.value)} required />
      <TextField label={t("slot.field.coinIn")} value={coinIn} onChange={(e) => setCoinIn(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.field.coinOut")} value={coinOut} onChange={(e) => setCoinOut(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.field.jackpot")} value={jackpot} onChange={(e) => setJackpot(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.field.games")} value={games} onChange={(e) => setGames(e.target.value)} required inputMode="numeric" />
      <TextField label={t("slot.field.drop")} value={drop} onChange={(e) => setDrop(e.target.value)} inputMode="decimal" />
      <label className="field">
        <span>{t("slot.field.reset")}</span>
        <input type="checkbox" checked={isReset} onChange={(e) => setIsReset(e.target.checked)} />
      </label>
      <TextField label={t("slot.field.note")} value={note} onChange={(e) => setNote(e.target.value)} maxLength={200} />
      <p className="hint span-all">{t("slot.reading.hint")}</p>
    </OperationForm>
  );
}

/** Sayaç düzeltmesi (slot.meters:adjust): iş gününe eksi/artı fark ekler, okuma değişmez. */
export function AdjustmentForm({
  machines,
  presetMachineId,
  onCancel,
  onDone,
}: {
  machines: readonly SlotMachine[] | undefined;
  presetMachineId: string;
  onCancel: () => void;
  onDone: () => void;
}) {
  const { t } = useI18n();
  const [machineId, setMachineId] = useState(presetMachineId);
  const [day, setDay] = useState(() => toLocalInputValue(new Date()).slice(0, 10));
  const [coinIn, setCoinIn] = useState("0");
  const [coinOut, setCoinOut] = useState("0");
  const [jackpot, setJackpot] = useState("0");
  const [games, setGames] = useState("0");
  const [drop, setDrop] = useState("0");
  const [note, setNote] = useState("");
  const [reference] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("slot.adjust.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const machine = (machines ?? []).find((m) => m.machineId === machineId);
        const coinInValue = parseMeterDelta(coinIn);
        const coinOutValue = parseMeterDelta(coinOut);
        const jackpotValue = parseMeterDelta(jackpot);
        const gamesValue = parseGamesDelta(games);
        const dropValue = parseMeterDelta(drop);
        if (!machine || !day || note.trim() === "") return null;
        if (coinInValue === null || coinOutValue === null || jackpotValue === null || gamesValue === null || dropValue === null) return null;
        if (!hasNonZeroDelta([coinInValue, coinOutValue, jackpotValue, gamesValue, dropValue])) return null;
        return (api) =>
          createSlotService(api).recordAdjustment(
            {
              assetNumber: machine.assetNumber,
              businessDate: day,
              coinIn: coinInValue,
              coinOut: coinOutValue,
              jackpot: jackpotValue,
              gamesPlayed: gamesValue,
              drop: dropValue,
              note: note.trim(),
              reference,
            },
            reasonCode,
          );
      }}
    >
      <MachineSelectField machines={machines} value={machineId} onChange={setMachineId} required />
      <TextField label={t("slot.adjust.day")} type="date" value={day} onChange={(e) => setDay(e.target.value)} required />
      <TextField label={t("slot.field.coinIn")} value={coinIn} onChange={(e) => setCoinIn(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.field.coinOut")} value={coinOut} onChange={(e) => setCoinOut(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.field.jackpot")} value={jackpot} onChange={(e) => setJackpot(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.field.games")} value={games} onChange={(e) => setGames(e.target.value)} required inputMode="numeric" />
      <TextField label={t("slot.field.drop")} value={drop} onChange={(e) => setDrop(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.field.note")} value={note} onChange={(e) => setNote(e.target.value)} maxLength={500} required />
      <p className="hint span-all">{t("slot.adjust.hint")}</p>
    </OperationForm>
  );
}

const CSV_HEADER_HINT = "asset_number,read_at,coin_in,coin_out,jackpot,games_played";

/**
 * CSV içe aktarma penceresi (slot.meters:import): metin yapıştır ya da dosya seç, önizle, hatalı satırları gör, içe aktar.
 * Önizleme istemcide yapılır (sunucuda ön izleme ucu yoktur); sunucu da her satırı ayrı değerlendirir ve hataları raporlar.
 */
export function CsvImportForm({ onCancel }: { onCancel: () => void }) {
  const { t } = useI18n();
  const [csv, setCsv] = useState("");
  const [report, setReport] = useState<SlotImportReport | null>(null);
  const preview = previewCsv(csv);
  const mutation = useApiMutation(
    (api, input: { csv: string; reasonCode: string }) => createSlotService(api).importCsv(input.csv, input.reasonCode),
    (result) => setReport(result),
  );
  const blocked = csv.trim().length === 0 || preview.headerProblem !== null || preview.tooManyRows;

  const loadFile = async (file: File | undefined) => {
    if (!file) return;
    setCsv(await file.text());
    setReport(null);
  };

  return (
    <div className="action-form">
      <p className="hint">{t("slot.csv.hint")}</p>
      <code className="mono">{CSV_HEADER_HINT}</code>
      <label className="field">
        <span>{t("slot.csv.file")}</span>
        <input type="file" accept=".csv,text/csv" onChange={(e) => void loadFile(e.target.files?.[0])} />
      </label>
      <label className="field">
        <span>{t("slot.csv.text")}</span>
        <textarea rows={6} value={csv} onChange={(e) => { setCsv(e.target.value); setReport(null); }} spellCheck={false} />
      </label>

      {csv.trim().length > 0 ? <CsvPreviewTable preview={preview} /> : <p className="muted">{t("slot.csv.empty")}</p>}

      <ActionForm
        submitLabel={t("slot.csv.submit")}
        pending={mutation.pending}
        error={mutation.error}
        succeeded={false}
        onSubmit={(reasonCode) => {
          if (blocked) return;
          void mutation.run({ csv, reasonCode });
        }}
        secondary={<Button onClick={onCancel}>{t("common.cancel")}</Button>}
      />
      {report ? <ImportResult report={report} /> : null}
    </div>
  );
}

function CsvPreviewTable({ preview }: { preview: ReturnType<typeof previewCsv> }) {
  const { t } = useI18n();
  if (preview.headerProblem === "empty") return <p className="field-error">{t("slot.csv.headerEmpty")}</p>;
  if (preview.headerProblem === "missing")
    return <p className="field-error">{t("slot.csv.headerMissing", { columns: preview.missingColumns.join(", ") })}</p>;
  return (
    <section aria-label={t("slot.csv.preview")}>
      <p>
        {t("slot.csv.summary", { rows: preview.dataRows, valid: preview.validCount, errors: preview.errorCount })}
      </p>
      {preview.tooManyRows ? <p className="field-error">{t("slot.csv.tooMany", { max: CSV_MAX_ROWS })}</p> : null}
      {preview.errorCount > 0 ? <p className="info-note warn">{t("slot.csv.errorsSkipped")}</p> : null}
      <div className="grid-scroll">
        <table className="grid compact" aria-label={t("slot.csv.preview")}>
          <thead>
            <tr>
              <th scope="col">{t("slot.csv.line")}</th>
              <th scope="col">{t("slot.field.assetNumber")}</th>
              <th scope="col">{t("slot.field.readAt")}</th>
              <th scope="col">{t("common.status")}</th>
            </tr>
          </thead>
          <tbody>
            {preview.lines.slice(0, 50).map((l) => (
              <tr key={l.line}>
                <td className="num">{l.line}</td>
                <td>{l.asset || "—"}</td>
                <td>{l.readAt || "—"}</td>
                <td>{l.valid ? t("slot.csv.ok") : `${t("slot.csv.error")}: ${l.problems.map((p) => problemText(t, p)).join("; ")}`}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {preview.lines.length > 50 ? <p className="hint">{t("slot.csv.more", { count: preview.lines.length - 50 })}</p> : null}
    </section>
  );
}

function problemText(t: ReturnType<typeof useI18n>["t"], problem: string): string {
  if (problem === "cellCount") return t("slot.csv.cellCount");
  if (problem === "asset") return t("slot.csv.assetEmpty");
  if (problem === "readAt") return t("slot.csv.readAtInvalid");
  if (problem === "number:games_played") return t("slot.csv.numberInvalid", { column: "games_played" });
  return t("slot.csv.numberInvalid", { column: problem.replace("number:", "") });
}

function ImportResult({ report }: { report: SlotImportReport }) {
  const { t } = useI18n();
  return (
    <section className="panel-pad" aria-live="polite">
      <p className="success" role="status">
        {t("slot.csv.result", { imported: report.imported, errors: report.errors.length })}
      </p>
      {report.errors.length > 0 ? (
        <div className="grid-scroll">
          <table className="grid compact" aria-label={t("slot.csv.serverErrors")}>
            <thead>
              <tr>
                <th scope="col">{t("slot.csv.line")}</th>
                <th scope="col">{t("slot.csv.code")}</th>
                <th scope="col">{t("slot.csv.message")}</th>
              </tr>
            </thead>
            <tbody>
              {report.errors.map((e) => (
                <tr key={`${e.line}-${e.code}`}>
                  <td className="num">{e.line}</td>
                  <td><code>{e.code}</code></td>
                  <td>{e.message}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
    </section>
  );
}
