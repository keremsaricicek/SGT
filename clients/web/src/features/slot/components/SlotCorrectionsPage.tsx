"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { newRequestId } from "@/shared/format/decimal";
import { formatAmount, formatDateTime, formatInteger, localInputToIso } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createSlotService } from "../api/slotService";
import type { SlotCorrection, SlotMachine, SlotMeters } from "../api/slotService";
import { parseGamesPlayed, parseMeterAmount, toLocalInputValue } from "../api/slotRules";
import { useSlotMachines } from "../hooks/useSlot";
import { SCREEN_INVENTORY } from "../screens";
import { MachineSelectField } from "./MachineSelectField";

type Money = number | string | null | undefined;

function show(locale: "tr" | "en", value: Money, fallback = "—"): string {
  return value === null || value === undefined ? fallback : formatAmount(locale, value);
}

/** Mevcut ve önerilen durum yan yana (alan, mevcut, önerilen). Yalnızca gösterir; fark hesaplanmaz. */
export function StateComparison({ item }: { item: SlotCorrection }) {
  const { t, locale } = useI18n();
  const current: Partial<SlotMeters> = item.currentMeters ?? {};
  const proposed = item.proposedMeters;
  const rows: [string, string, string][] = [
    [t("slot.corrections.lastRead"), formatDateTime(locale, item.currentLastReadAt), formatDateTime(locale, item.proposedLastReadAt)],
    [t("slot.field.coinIn"), show(locale, current.coinIn), show(locale, proposed.coinIn)],
    [t("slot.field.coinOut"), show(locale, current.coinOut), show(locale, proposed.coinOut)],
    [t("slot.field.jackpot"), show(locale, current.jackpot), show(locale, proposed.jackpot)],
    [t("slot.field.games"), current.gamesPlayed === undefined ? "—" : formatInteger(locale, current.gamesPlayed), formatInteger(locale, proposed.gamesPlayed)],
    [t("slot.field.drop"), show(locale, current.drop), show(locale, proposed.drop)],
  ];
  return (
    <table className="grid compact" aria-label={t("slot.corrections.compare")}>
      <thead>
        <tr>
          <th scope="col">{t("slot.corrections.field")}</th>
          <th scope="col" className="num">{t("slot.corrections.current")}</th>
          <th scope="col" className="num">{t("slot.corrections.proposed")}</th>
        </tr>
      </thead>
      <tbody>
        {rows.map(([label, now, next]) => (
          <tr key={label}>
            <td>{label}</td>
            <td className="num">{now}</td>
            <td className="num">{next}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function RequestForm({ machines, onCancel, onDone }: { machines: readonly SlotMachine[] | undefined; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [machineId, setMachineId] = useState("");
  const [at, setAt] = useState(() => toLocalInputValue(new Date()));
  const [coinIn, setCoinIn] = useState("");
  const [coinOut, setCoinOut] = useState("");
  const [jackpot, setJackpot] = useState("0");
  const [games, setGames] = useState("");
  const [drop, setDrop] = useState("");
  const [note, setNote] = useState("");
  const [supersedes, setSupersedes] = useState(false);
  const [reference] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("slot.corrections.requestSubmit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const machine = (machines ?? []).find((m) => m.machineId === machineId);
        const iso = localInputToIso(at);
        const inValue = parseMeterAmount(coinIn);
        const outValue = parseMeterAmount(coinOut);
        const jackpotValue = parseMeterAmount(jackpot);
        const gamesValue = parseGamesPlayed(games);
        const dropValue = drop.trim() === "" ? null : parseMeterAmount(drop);
        const text = note.trim();
        if (!machine || !iso || inValue === null || outValue === null || jackpotValue === null || gamesValue === null) return null;
        if (drop.trim() !== "" && dropValue === null) return null;
        if (text.length === 0 || text.length > 500) return null;
        return (api) =>
          createSlotService(api).requestCorrection(
            {
              assetNumber: machine.assetNumber,
              newLastReadAt: iso,
              coinIn: inValue,
              coinOut: outValue,
              jackpot: jackpotValue,
              gamesPlayed: gamesValue,
              drop: dropValue,
              note: text,
              reference,
              supersedesReadings: supersedes,
            },
            reasonCode,
          );
      }}
    >
      <MachineSelectField machines={machines} value={machineId} onChange={setMachineId} required />
      <TextField label={t("slot.corrections.newLastRead")} type="datetime-local" value={at} onChange={(e) => setAt(e.target.value)} required />
      <TextField label={t("slot.field.coinIn")} value={coinIn} onChange={(e) => setCoinIn(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.field.coinOut")} value={coinOut} onChange={(e) => setCoinOut(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.field.jackpot")} value={jackpot} onChange={(e) => setJackpot(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.field.games")} value={games} onChange={(e) => setGames(e.target.value)} required inputMode="numeric" />
      <TextField label={t("slot.field.drop")} value={drop} onChange={(e) => setDrop(e.target.value)} inputMode="decimal" />
      <TextField label={t("slot.field.note")} value={note} onChange={(e) => setNote(e.target.value)} required maxLength={500} />
      <label className="field span-all">
        <span>{t("slot.corrections.supersedes")}</span>
        <input type="checkbox" checked={supersedes} onChange={(e) => setSupersedes(e.target.checked)} />
      </label>
      <p className="hint span-all">{t("slot.corrections.supersedesHint")}</p>
    </OperationForm>
  );
}

function DecisionForm({ item, onCancel, onDone }: { item: SlotCorrection; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [approve, setApprove] = useState("true");
  return (
    <OperationForm
      submitLabel={t("common.decide")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (api) => createSlotService(api).decideCorrection(item.correctionId, approve === "true", reasonCode)}
    >
      <div className="span-all">
        <h3>{t("slot.corrections.compare")}</h3>
        <StateComparison item={item} />
      </div>
      {item.isStale ? <p className="info-note warn span-all" role="alert">{t("slot.corrections.stale")}</p> : null}
      <SelectField label={t("common.decision")} value={approve} onChange={(e) => setApprove(e.target.value)}>
        <option value="true">{t("common.approve")}</option>
        <option value="false">{t("common.reject")}</option>
      </SelectField>
      <p className="hint span-all">{t("slot.corrections.decisionHint")}</p>
    </OperationForm>
  );
}

function CorrectionsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<{ kind: "request" } | { kind: "decide"; item: SlotCorrection } | null>(null);
  const machines = useSlotMachines(token);
  const list = useApiQuery(`slot/state-corrections#${token}`, (api) => createSlotService(api).corrections());
  const close = () => setActive(null);
  const refresh = () => setToken((n) => n + 1);
  const canRequest = policy.can(SCREEN_INVENTORY, "request_correction");
  const canApprove = policy.can(SCREEN_INVENTORY, "approve_correction");

  return (
    <Page
      title={t("slot.corrections.title")}
      meta={list.data ? t("common.records", { count: list.data.length }) : null}
      actions={
        <>
          {canRequest ? (
            <Button icon="add" onClick={() => setActive({ kind: "request" })}>{t("slot.corrections.request")}</Button>
          ) : null}
          <Button icon="refresh" onClick={refresh}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? machines.error} />
      <p className="info-note">{t("slot.corrections.note")}</p>
      <Section flush>
        <DataGrid<SlotCorrection>
          label={t("slot.corrections.title")}
          rows={list.data}
          loading={list.loading}
          rowKey={(c) => c.correctionId}
          columns={[
            { key: "asset", header: t("slot.inventory.assetNumber"), cell: (c) => <strong>{c.assetNumber}</strong> },
            { key: "current", header: t("slot.corrections.current"), cell: (c) => formatDateTime(locale, c.currentLastReadAt) },
            { key: "proposed", header: t("slot.corrections.proposed"), cell: (c) => formatDateTime(locale, c.proposedLastReadAt) },
            { key: "note", header: t("slot.field.note"), cell: (c) => c.note },
            { key: "expires", header: t("slot.corrections.expiresAt"), cell: (c) => formatDateTime(locale, c.expiresAt) },
            { key: "stale", header: t("common.status"), cell: (c) => (c.isStale ? <Badge tone="warning">{t("slot.corrections.staleBadge")}</Badge> : <Badge tone="info">{t("slot.corrections.pending")}</Badge>) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (c) =>
                canApprove ? (
                  <Button size="small" onClick={() => setActive({ kind: "decide", item: c })}>
                    {t("slot.corrections.decide")}
                  </Button>
                ) : null,
            },
          ]}
        />
      </Section>

      <OperationDialog open={active?.kind === "request"} title={t("slot.corrections.requestTitle")} onClose={close}>
        {active?.kind === "request" ? <RequestForm machines={machines.data} onCancel={close} onDone={() => { close(); refresh(); }} /> : null}
      </OperationDialog>
      <OperationDialog open={active?.kind === "decide"} title={t("slot.corrections.decideTitle")} onClose={close}>
        {active?.kind === "decide" ? <DecisionForm item={active.item} onCancel={close} onDone={() => { close(); refresh(); }} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function SlotCorrectionsPage() {
  return (
    <ScreenGuard screen={SCREEN_INVENTORY}>
      <CorrectionsContent />
    </ScreenGuard>
  );
}
