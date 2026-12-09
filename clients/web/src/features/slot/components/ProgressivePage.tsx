"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useCurrentUserId } from "@/shared/auth/useCurrentUserId";
import { newRequestId, parsePositiveAmount } from "@/shared/format/decimal";
import { formatDateTime } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n, useT } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { AmountField, CurrencyField } from "@/shared/ui/MoneyFields";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { DefineProgressiveInput, ProgressiveHitView, ProgressiveLevel, ProgressiveMovementView, ProgressiveView } from "../api/progressiveService";
import { PROGRESSIVE_LEVELS, createProgressiveService } from "../api/progressiveService";
import { useSlotMachines } from "../hooks/useSlot";
import { SCREEN_PROGRESSIVE } from "../screens";
import { MachineSelectField } from "./MachineSelectField";

const SCREEN = SCREEN_PROGRESSIVE;

function DefineForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const [jackpotId] = useState(newRequestId);
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [level, setLevel] = useState<ProgressiveLevel>("Mini");
  const [currency, setCurrency] = useState("TRY");
  const [seed, setSeed] = useState("");
  const [percent, setPercent] = useState("");
  const [ceiling, setCeiling] = useState("");
  return (
    <OperationForm
      submitLabel={t("progressive.define")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const seedValue = parsePositiveAmount(seed);
        const pct = Number(percent);
        const ceilingValue = ceiling.trim() === "" ? null : parsePositiveAmount(ceiling);
        if (!code.trim() || !name.trim() || !seedValue || !Number.isFinite(pct) || pct <= 0 || pct > 100 || (ceiling.trim() !== "" && !ceilingValue)) return null;
        const body: DefineProgressiveInput = {
          jackpotId,
          code: code.trim(),
          name: name.trim(),
          level,
          currency,
          seed: seedValue,
          contributionPercent: pct,
          ceiling: ceilingValue,
          reasonCode,
        };
        return (api) => createProgressiveService(api).define(body);
      }}
    >
      <TextField label={t("progressive.code")} value={code} onChange={(e) => setCode(e.target.value)} required />
      <TextField label={t("progressive.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <SelectField label={t("progressive.level")} value={level} onChange={(e) => setLevel(e.target.value as ProgressiveLevel)} required>
        {PROGRESSIVE_LEVELS.map((l) => (
          <option key={l} value={l}>
            {t(`progressive.level.${l}`)}
          </option>
        ))}
      </SelectField>
      <CurrencyField value={currency} onChange={setCurrency} />
      <AmountField label={t("progressive.seed")} value={seed} onChange={setSeed} />
      <TextField label={t("progressive.percent")} type="number" step="any" min={0} max={100} value={percent} onChange={(e) => setPercent(e.target.value)} required />
      <AmountField label={t("progressive.ceiling")} value={ceiling} onChange={setCeiling} />
    </OperationForm>
  );
}

function ContributeForm({ jackpot, onCancel, onDone }: { jackpot: ProgressiveView; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const [base, setBase] = useState("");
  const requestId = useRequestId(`contribute:${jackpot.id}:${base}`);
  return (
    <OperationForm
      submitLabel={t("progressive.contribute")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(base);
        if (!value) return null;
        return (api) => createProgressiveService(api).contribute(jackpot.id, requestId, Number(value), reasonCode);
      }}
    >
      <AmountField label={t("progressive.base")} value={base} onChange={setBase} />
    </OperationForm>
  );
}

function HitForm({ jackpot, onCancel, onDone }: { jackpot: ProgressiveView; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const machines = useSlotMachines(0);
  const [machineId, setMachineId] = useState("");
  const [note, setNote] = useState("");
  const hitId = useRequestId(`hit:${jackpot.id}:${machineId}`);
  const machine = machines.data?.find((m) => m.machineId === machineId);
  return (
    <OperationForm
      submitLabel={t("progressive.requestHit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        if (!machine) return null;
        const text = note.trim() === "" ? null : note.trim();
        return (api) => createProgressiveService(api).requestHit(jackpot.id, hitId, machine.assetNumber, text, reasonCode);
      }}
    >
      <MachineSelectField machines={machines.data ?? []} value={machineId} onChange={setMachineId} required />
      <TextField label={t("progressive.note")} value={note} onChange={(e) => setNote(e.target.value)} className="span-all" />
    </OperationForm>
  );
}

type Active =
  | { readonly kind: "define" }
  | { readonly kind: "active"; readonly jackpot: ProgressiveView }
  | { readonly kind: "contribute"; readonly jackpot: ProgressiveView }
  | { readonly kind: "hit"; readonly jackpot: ProgressiveView }
  | { readonly kind: "decide"; readonly hit: ProgressiveHitView }
  | null;

function ProgressiveContent() {
  const t = useT();
  const { locale } = useI18n();
  const { policy: access } = useAccess();
  const me = useCurrentUserId();
  const [token, setToken] = useState(0);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [active, setActive] = useState<Active>(null);
  const list = useApiQuery(`slot/progressives#${token}`, (api) => createProgressiveService(api).list());
  const hits = useApiQuery(`slot/progressive-hits#${token}`, (api) => createProgressiveService(api).hits(false));
  const selected = list.data?.find((j) => j.id === selectedId);
  const movements = useApiQuery(selected ? `slot/progressives/${selected.id}/movements#${token}` : null, (api) =>
    createProgressiveService(api).movements(selected?.id ?? ""),
  );
  const close = () => setActive(null);
  const done = () => {
    close();
    setToken((n) => n + 1);
  };
  const title =
    active?.kind === "define" ? t("progressive.define")
    : active?.kind === "active" ? (active.jackpot.isActive ? t("progressive.deactivate") : t("progressive.activate"))
    : active?.kind === "contribute" ? t("progressive.contribute")
    : active?.kind === "hit" ? t("progressive.requestHit")
    : t("common.decision");

  return (
    <Page
      title={t("progressive.title")}
      meta={list.data ? t("common.records", { count: list.data.length }) : null}
      actions={
        <>
          <Can screen={SCREEN} action="define">
            <Button icon="add" onClick={() => setActive({ kind: "define" })}>{t("progressive.define")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? hits.error ?? movements.error} />
      <Section title={t("progressive.list")} flush>
        <DataGrid<ProgressiveView>
          label={t("progressive.list")}
          rows={list.data}
          loading={list.loading}
          rowKey={(j) => j.id}
          rowClassName={(j) => (j.id === selectedId ? "row-selected" : undefined)}
          columns={[
            { key: "name", header: t("progressive.name"), className: "wrap", cell: (j) => j.name },
            { key: "level", header: t("progressive.level"), cell: (j) => t(`progressive.level.${j.level as ProgressiveLevel}`) },
            { key: "balance", header: t("progressive.balance"), align: "end", cell: (j) => <><span className="muted">{j.currency}</span> <Amount value={j.balance} /></> },
            { key: "percent", header: t("progressive.percent"), align: "end", cell: (j) => `${j.contributionPercent}%` },
            { key: "ceiling", header: t("progressive.ceiling"), align: "end", cell: (j) => (j.ceiling == null ? "—" : <Amount value={j.ceiling} />) },
            { key: "state", header: t("common.status"), cell: (j) => <Badge tone={j.isActive ? "success" : "neutral"}>{j.isActive ? t("progressive.active") : t("progressive.passive")}</Badge> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.details")}</span>,
              className: "actions",
              cell: (j) => (
                <span className="row-actions">
                  <Button size="small" aria-pressed={j.id === selectedId} onClick={() => setSelectedId(j.id)}>{t("common.details")}</Button>
                  <Can screen={SCREEN} action="define">
                    <Button size="small" onClick={() => setActive({ kind: "active", jackpot: j })}>
                      {j.isActive ? t("progressive.deactivate") : t("progressive.activate")}
                    </Button>
                  </Can>
                </span>
              ),
            },
          ]}
        />
      </Section>
      {selected ? (
        <Section title={selected.name} aside={<span className="row-actions">
          <Can screen={SCREEN} action="contribute">
            <Button size="small" onClick={() => setActive({ kind: "contribute", jackpot: selected })}>{t("progressive.contribute")}</Button>
          </Can>
          <Can screen={SCREEN} action="request_hit">
            <Button size="small" disabled={!selected.isActive} onClick={() => setActive({ kind: "hit", jackpot: selected })}>{t("progressive.requestHit")}</Button>
          </Can>
        </span>} flush>
          <DataGrid<ProgressiveMovementView>
            label={t("progressive.movements")}
            rows={movements.data}
            loading={movements.loading}
            rowKey={(m) => m.requestId}
            columns={[
              { key: "at", header: t("common.requestedAt"), cell: (m) => formatDateTime(locale, m.at) },
              { key: "kind", header: t("common.kind"), cell: (m) => t(m.kind === "Hit" ? "progressive.kind.Hit" : "progressive.kind.Contribution") },
              { key: "delta", header: t("progressive.delta"), align: "end", cell: (m) => <Amount value={m.delta} signed /> },
              { key: "after", header: t("progressive.balance"), align: "end", cell: (m) => <Amount value={m.balanceAfter} /> },
            ]}
          />
        </Section>
      ) : null}
      {access.canView(SCREEN) ? (
        <Section title={t("progressive.hits")} flush>
          <DataGrid<ProgressiveHitView>
            label={t("progressive.hits")}
            rows={hits.data}
            loading={hits.loading}
            rowKey={(h) => h.hitId}
            columns={[
              { key: "asset", header: t("progressive.asset"), cell: (h) => h.assetNumber },
              { key: "award", header: t("progressive.award"), align: "end", cell: (h) => <Amount value={h.expectedAward} /> },
              { key: "at", header: t("common.requestedAt"), cell: (h) => formatDateTime(locale, h.requestedAt) },
              { key: "status", header: t("common.status"), cell: (h) => <StatusBadge status={h.status} /> },
              {
                key: "actions",
                header: <span className="visually-hidden">{t("common.decision")}</span>,
                className: "actions",
                cell: (h) =>
                  h.status === "Pending" && access.can(SCREEN, "approve_hit") && h.requestedBy !== me ? (
                    <Button size="small" onClick={() => setActive({ kind: "decide", hit: h })}>{t("common.decide")}</Button>
                  ) : null,
              },
            ]}
          />
        </Section>
      ) : null}
      <OperationDialog open={active !== null} title={title} onClose={close}>
        {active?.kind === "define" ? <DefineForm onCancel={close} onDone={done} /> : null}
        {active?.kind === "active" ? (
          <OperationForm
            submitLabel={title}
            onCancel={close}
            onDone={done}
            build={(reasonCode) => (api) => createProgressiveService(api).setActive(active.jackpot.id, !active.jackpot.isActive, reasonCode)}
          >
            <p className="span-all">{active.jackpot.name}</p>
          </OperationForm>
        ) : null}
        {active?.kind === "contribute" ? <ContributeForm jackpot={active.jackpot} onCancel={close} onDone={done} /> : null}
        {active?.kind === "hit" ? <HitForm jackpot={active.jackpot} onCancel={close} onDone={done} /> : null}
        {active?.kind === "decide" ? (
          <DecisionForm
            onCancel={close}
            onDone={done}
            decide={(approve, reasonCode) => (api) => createProgressiveService(api).decideHit(active.hit.hitId, approve, Number(active.hit.expectedAward), reasonCode)}
          >
            <p className="span-all">
              {active.hit.assetNumber} · <Amount value={active.hit.expectedAward} />
            </p>
          </DecisionForm>
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function ProgressivePage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <ProgressiveContent />
    </ScreenGuard>
  );
}
