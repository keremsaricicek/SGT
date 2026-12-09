"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { newRequestId } from "@/shared/format/decimal";
import { formatDateTime, formatDate } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { createSlotOpsService } from "../api/slotOpsService";
import type { SlotDropCount, SlotDropReversal } from "../api/slotOpsService";
import { isZeroAmount, parseCountedAmount, validNote } from "../api/slotRules";
import { useSlotMachines } from "../hooks/useSlot";
import { SCREEN_DROP_COUNT } from "../screens";
import type { SlotMachine } from "../api/slotService";
import { MachineSelectField } from "./MachineSelectField";

type Active =
  | { readonly mode: "count" }
  | { readonly mode: "reversal"; readonly count: SlotDropCount }
  | { readonly mode: "decide"; readonly item: SlotDropReversal }
  | null;

function CountForm({ machines, onCancel, onDone }: { machines: readonly SlotMachine[]; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [machineId, setMachineId] = useState("");
  const [counted, setCounted] = useState("");
  const [note, setNote] = useState("");
  const [countId] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("slot.drop.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const machine = machines.find((m) => m.machineId === machineId);
        const countedValue = parseCountedAmount(counted);
        if (!machine || countedValue === null) return null;
        const text = note.trim();
        if (text.length > 500) return null;
        return (api) =>
          createSlotOpsService(api).recordDropCount(
            { countId, assetNumber: machine.assetNumber, counted: countedValue, note: text.length > 0 ? text : null },
            reasonCode,
          );
      }}
    >
      <MachineSelectField machines={machines} value={machineId} onChange={setMachineId} required />
      <TextField label={t("slot.drop.counted")} value={counted} onChange={(e) => setCounted(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.field.note")} value={note} onChange={(e) => setNote(e.target.value)} maxLength={500} />
      <p className="hint span-all">{t("slot.drop.hint")}</p>
    </OperationForm>
  );
}

function ReversalForm({ count, onCancel, onDone }: { count: SlotDropCount; onCancel: () => void; onDone: () => void }) {
  const { t, locale } = useI18n();
  const [note, setNote] = useState("");
  const [reversalId] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("slot.drop.requestSubmit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const text = validNote(note);
        if (!text) return null;
        return (api) => createSlotOpsService(api).requestDropReversal(count.countId, reversalId, text, reasonCode);
      }}
    >
      <p className="span-all">
        {count.assetNumber} · {formatDate(locale, count.businessDate)} · <Amount value={count.counted} />
      </p>
      <TextField label={t("slot.field.note")} value={note} onChange={(e) => setNote(e.target.value)} required maxLength={500} />
      <p className="hint span-all">{t("slot.drop.reversalHint")}</p>
    </OperationForm>
  );
}

function DropCountContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [onlyVariance, setOnlyVariance] = useState(true);
  const [active, setActive] = useState<Active>(null);
  const machines = useSlotMachines(0);
  const counts = useApiQuery("slot/drop-counts", (api) => createSlotOpsService(api).dropCounts(null));
  const reversals = useApiQuery("slot/drop-count-reversals", (api) => createSlotOpsService(api).dropReversals());
  const close = () => setActive(null);
  const done = () => {
    close();
    counts.reload();
    reversals.reload();
  };
  const canCount = policy.can(SCREEN_DROP_COUNT, "count");
  const canRequest = policy.can(SCREEN_DROP_COUNT, "request_reversal");
  const canApprove = policy.can(SCREEN_DROP_COUNT, "approve_reversal");

  const allCounts = counts.data ?? [];
  const rows = onlyVariance ? allCounts.filter((c) => !isZeroAmount(c.variance)) : allCounts;
  const countById = new Map(allCounts.map((c) => [c.countId, c] as const));

  return (
    <Page
      title={t("slot.drop.title")}
      meta={counts.data ? t("common.records", { count: allCounts.length }) : null}
      actions={
        <>
          {canCount ? <Button icon="add" onClick={() => setActive({ mode: "count" })}>{t("slot.drop.count")}</Button> : null}
          <Button icon="refresh" onClick={done}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={counts.error ?? reversals.error ?? machines.error} />
      <Section title={t("slot.drop.varianceList")} flush>
        <div className="grid-filter">
          <label className="field">
            <span>{t("slot.drop.onlyVariance")}</span>
            <input type="checkbox" checked={onlyVariance} onChange={(e) => setOnlyVariance(e.target.checked)} />
          </label>
        </div>
        <DataGrid<SlotDropCount>
          label={t("slot.drop.varianceList")}
          rows={rows}
          loading={counts.loading}
          rowKey={(c) => c.countId}
          columns={[
            { key: "asset", header: t("slot.inventory.assetNumber"), cell: (c) => <strong>{c.assetNumber}</strong> },
            { key: "day", header: t("slot.drop.businessDate"), cell: (c) => formatDate(locale, c.businessDate) },
            { key: "counted", header: t("slot.drop.counted"), align: "end", cell: (c) => <><span className="muted">{c.currency}</span> <Amount value={c.counted} /></> },
            { key: "meter", header: t("slot.drop.meterDrop"), align: "end", cell: (c) => <Amount value={c.meterDrop} /> },
            { key: "variance", header: t("slot.drop.variance"), align: "end", cell: (c) => <Amount value={c.variance ?? "0"} signed /> },
            {
              key: "flags",
              header: t("common.status"),
              cell: (c) => (
                <>
                  {c.overThreshold ? <Badge tone="warning">{t("slot.drop.over")}</Badge> : null}
                  {c.isReversed ? <Badge tone="neutral">{t("slot.drop.reversed")}</Badge> : null}
                </>
              ),
            },
            { key: "at", header: t("slot.drop.countedAt"), cell: (c) => formatDateTime(locale, c.countedAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (c) =>
                canRequest && !c.isReversed ? (
                  <Button size="small" onClick={() => setActive({ mode: "reversal", count: c })}>{t("slot.drop.requestReversal")}</Button>
                ) : null,
            },
          ]}
        />
      </Section>

      <Section title={t("slot.drop.reversalQueue")} flush>
        <DataGrid<SlotDropReversal>
          label={t("slot.drop.reversalQueue")}
          rows={reversals.data}
          loading={reversals.loading}
          rowKey={(r) => r.reversalId}
          columns={[
            { key: "asset", header: t("slot.inventory.assetNumber"), cell: (r) => <strong>{countById.get(r.countId)?.assetNumber ?? "—"}</strong> },
            { key: "day", header: t("slot.drop.businessDate"), cell: (r) => formatDate(locale, countById.get(r.countId)?.businessDate ?? null) },
            { key: "note", header: t("slot.field.note"), cell: (r) => r.note },
            { key: "requested", header: t("slot.drop.requestedAt"), cell: (r) => formatDateTime(locale, r.requestedAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (r) =>
                canApprove ? (
                  <Button size="small" onClick={() => setActive({ mode: "decide", item: r })}>{t("common.decide")}</Button>
                ) : null,
            },
          ]}
        />
      </Section>

      <OperationDialog open={active?.mode === "count"} title={t("slot.drop.countTitle")} onClose={close}>
        {active?.mode === "count" ? <CountForm machines={machines.data ?? []} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
      <OperationDialog open={active?.mode === "reversal"} title={t("slot.drop.reversalTitle")} onClose={close}>
        {active?.mode === "reversal" ? <ReversalForm count={active.count} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
      <OperationDialog open={active?.mode === "decide"} title={t("slot.drop.decideTitle")} onClose={close}>
        {active?.mode === "decide" ? (
          <DecisionForm
            onCancel={close}
            onDone={done}
            decide={(approve, reasonCode) => (api) => createSlotOpsService(api).decideDropReversal(active.item.reversalId, approve, reasonCode)}
          >
            <p className="span-all">{t("slot.drop.reversalHint")}</p>
          </DecisionForm>
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function DropCountPage() {
  return (
    <ScreenGuard screen={SCREEN_DROP_COUNT}>
      <DropCountContent />
    </ScreenGuard>
  );
}
