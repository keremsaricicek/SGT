"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { newRequestId, parsePositiveAmount } from "@/shared/format/decimal";
import { formatDateTime, localInputToIso } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { StatusBadge } from "@/shared/ui/status";
import { createSlotOpsService, HANDPAY_KINDS, HANDPAY_STATUSES } from "../api/slotOpsService";
import type { HandpayKind, HandpayStatus, SlotHandpay } from "../api/slotOpsService";
import { parseTaxPercent, toLocalInputValue, validNote } from "../api/slotRules";
import { useSlotMachines } from "../hooks/useSlot";
import { SCREEN_JACKPOT } from "../screens";
import type { SlotMachine } from "../api/slotService";
import { MachineSelectField } from "./MachineSelectField";

type Active = { readonly mode: "record" } | { readonly mode: "decide"; readonly item: SlotHandpay } | null;

function RecordForm({ machines, onCancel, onDone }: { machines: readonly SlotMachine[]; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [machineId, setMachineId] = useState("");
  const [kind, setKind] = useState<HandpayKind>("Jackpot");
  const [amount, setAmount] = useState("");
  const [tax, setTax] = useState("0");
  const [at, setAt] = useState(() => toLocalInputValue(new Date()));
  const [note, setNote] = useState("");
  const [handpayId] = useState(() => newRequestId());
  const selected = machines.find((m) => m.machineId === machineId);
  return (
    <OperationForm
      submitLabel={t("slot.jackpot.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const machine = selected;
        const amountValue = parsePositiveAmount(amount);
        const taxValue = parseTaxPercent(tax);
        const iso = localInputToIso(at);
        const text = validNote(note);
        if (!machine || !amountValue || taxValue === null || !iso || !text) return null;
        return (api) =>
          createSlotOpsService(api).recordHandpay(
            { handpayId, assetNumber: machine.assetNumber, kind, amount: amountValue, currency: machine.currency, occurredAt: iso, note: text, taxPercent: taxValue },
            reasonCode,
          );
      }}
    >
      <MachineSelectField machines={machines} value={machineId} onChange={setMachineId} required />
      <SelectField label={t("common.kind")} value={kind} onChange={(e) => setKind(e.target.value as HandpayKind)} required>
        {HANDPAY_KINDS.map((k) => (
          <option key={k} value={k}>
            {t(`slot.jackpot.kind.${k}`)}
          </option>
        ))}
      </SelectField>
      <TextField label={t("slot.jackpot.amount")} value={amount} onChange={(e) => setAmount(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.jackpot.tax")} value={tax} onChange={(e) => setTax(e.target.value)} required inputMode="decimal" />
      <TextField label={t("slot.jackpot.occurredAt")} type="datetime-local" value={at} onChange={(e) => setAt(e.target.value)} required />
      <TextField label={t("slot.field.note")} value={note} onChange={(e) => setNote(e.target.value)} required maxLength={500} />
      <p className="hint span-all">{t("slot.jackpot.hint")}</p>
      {selected ? <p className="hint span-all">{t("slot.jackpot.currencyNote", { currency: selected.currency })}</p> : null}
    </OperationForm>
  );
}

function DecideContent({ item, onCancel, onDone }: { item: SlotHandpay; onCancel: () => void; onDone: () => void }) {
  const { t, locale } = useI18n();
  return (
    <DecisionForm
      onCancel={onCancel}
      onDone={onDone}
      decide={(approve, reasonCode) => (api) => createSlotOpsService(api).decideHandpay(item.handpayId, approve, reasonCode)}
    >
      <dl className="span-all">
        <dt>{t("slot.inventory.assetNumber")}</dt>
        <dd>{item.assetNumber}</dd>
        <dt>{t("slot.jackpot.net")}</dt>
        <dd>
          {item.currency} <Amount value={item.netAmount} />
        </dd>
        <dt>{t("slot.jackpot.requestedAt")}</dt>
        <dd>{formatDateTime(locale, item.requestedAt)}</dd>
      </dl>
      <p className="hint span-all">{t("slot.jackpot.decideHint")}</p>
    </DecisionForm>
  );
}

function JackpotContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState<"" | HandpayStatus>("");
  const [active, setActive] = useState<Active>(null);
  const machines = useSlotMachines(0);
  const list = useApiQuery(`slot/handpays#${status}`, (api) => createSlotOpsService(api).handpays(status || null));
  const close = () => setActive(null);
  const done = () => {
    close();
    list.reload();
  };
  const canRecord = policy.can(SCREEN_JACKPOT, "record");
  const canApprove = policy.can(SCREEN_JACKPOT, "approve");

  return (
    <Page
      title={t("slot.jackpot.title")}
      meta={list.data ? t("common.records", { count: list.data.length }) : null}
      actions={
        <>
          {canRecord ? <Button icon="add" onClick={() => setActive({ mode: "record" })}>{t("slot.jackpot.record")}</Button> : null}
          <Button icon="refresh" onClick={() => list.reload()}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? machines.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value as "" | HandpayStatus)}>
            <option value="">{t("common.all")}</option>
            {HANDPAY_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<SlotHandpay>
          label={t("slot.jackpot.title")}
          rows={list.data}
          loading={list.loading}
          rowKey={(h) => h.handpayId}
          columns={[
            { key: "asset", header: t("slot.inventory.assetNumber"), cell: (h) => <strong>{h.assetNumber}</strong> },
            { key: "kind", header: t("common.kind"), cell: (h) => t(`slot.jackpot.kind.${h.kind as HandpayKind}`) },
            { key: "gross", header: t("slot.jackpot.gross"), align: "end", cell: (h) => <><span className="muted">{h.currency}</span> <Amount value={h.grossAmount} /></> },
            { key: "tax", header: t("slot.jackpot.taxPercent"), align: "end", cell: (h) => <Amount value={h.taxPercent} /> },
            { key: "net", header: t("slot.jackpot.net"), align: "end", cell: (h) => <><span className="muted">{h.currency}</span> <Amount value={h.netAmount} /></> },
            { key: "occurred", header: t("slot.jackpot.occurredAt"), cell: (h) => formatDateTime(locale, h.occurredAt) },
            { key: "status", header: t("common.status"), cell: (h) => <StatusBadge status={h.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (h) =>
                h.status === "Pending" && canApprove ? (
                  <Button size="small" onClick={() => setActive({ mode: "decide", item: h })}>{t("common.decide")}</Button>
                ) : null,
            },
          ]}
        />
      </Section>

      <OperationDialog open={active?.mode === "record"} title={t("slot.jackpot.recordTitle")} onClose={close}>
        {active?.mode === "record" ? <RecordForm machines={machines.data ?? []} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
      <OperationDialog open={active?.mode === "decide"} title={t("slot.jackpot.decideTitle")} onClose={close}>
        {active?.mode === "decide" ? <DecideContent item={active.item} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function JackpotPage() {
  return (
    <ScreenGuard screen={SCREEN_JACKPOT}>
      <JackpotContent />
    </ScreenGuard>
  );
}
