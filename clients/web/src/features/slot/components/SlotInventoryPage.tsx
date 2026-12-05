"use client";

import { useMemo, useState } from "react";
import type { ReactNode } from "react";
import { useRouter } from "next/navigation";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { routes } from "@/shared/navigation/routes";
import { formatAmount, formatDateTime, formatInteger } from "@/shared/format/format";
import { CURRENCIES } from "@/shared/format/decimal";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createSlotService } from "../api/slotService";
import type { SlotMachine, SlotReading } from "../api/slotService";
import { filterMachines } from "../api/slotRules";
import { useSlotMachines } from "../hooks/useSlot";
import { SCREEN_INVENTORY } from "../screens";
import { DefineMachineForm } from "./MachineForms";

function MachineDetail({ machineId }: { machineId: string }) {
  const { t, locale } = useI18n();
  const detail = useApiQuery(`slot/machines/${machineId}`, (api) => createSlotService(api).machine(machineId));
  const machine = detail.data?.machine;
  return (
    <>
      <ProblemAlert error={detail.error} />
      {machine ? <MachineFacts machine={machine} /> : <p className="muted">{detail.loading ? t("app.loading") : null}</p>}
      <Section title={t("slot.inventory.readings")} flush>
        <div className="grid-filter">
          <span className="hint">{t("slot.inventory.readingsHint")}</span>
        </div>
        <DataGrid<SlotReading>
          label={t("slot.inventory.readings")}
          rows={detail.data?.readings.slice(0, 50)}
          loading={detail.loading}
          rowKey={(r) => `${r.readAt}-${r.source}`}
          columns={[
            { key: "at", header: t("slot.field.readAt"), cell: (r) => formatDateTime(locale, r.readAt) },
            { key: "source", header: t("slot.inventory.source"), cell: (r) => (SOURCE_KEYS[r.source] ? t(SOURCE_KEYS[r.source] as "slot.source.Manual") : r.source) },
            { key: "in", header: t("slot.field.coinIn"), align: "end", cell: (r) => <Amount value={r.meters.coinIn} /> },
            { key: "out", header: t("slot.field.coinOut"), align: "end", cell: (r) => <Amount value={r.meters.coinOut} /> },
            { key: "games", header: t("slot.field.games"), align: "end", cell: (r) => formatInteger(locale, r.meters.gamesPlayed) },
            { key: "win", header: t("slot.perf.win"), align: "end", cell: (r) => <Amount value={r.deltaWin} signed /> },
            { key: "reset", header: t("slot.field.reset"), cell: (r) => (r.isReset ? t("common.yes") : t("common.no")) },
            { key: "note", header: t("slot.field.note"), cell: (r) => r.note ?? "—" },
          ]}
        />
      </Section>
    </>
  );
}

const SOURCE_KEYS: Partial<Record<string, "slot.source.Manual" | "slot.source.Import" | "slot.source.Device">> = {
  Manual: "slot.source.Manual",
  Import: "slot.source.Import",
  Device: "slot.source.Device",
};

function MachineFacts({ machine }: { machine: SlotMachine }) {
  const { t, locale } = useI18n();
  const meters = machine.lastMeters;
  const rows: [string, ReactNode][] = [
    [t("slot.inventory.assetNumber"), <strong key="a">{machine.assetNumber}</strong>],
    [t("slot.inventory.location"), machine.location],
    [t("slot.inventory.model"), `${machine.brand} · ${machine.model}`],
    [t("slot.inventory.denomination"), `${formatAmount(locale, machine.denomination)} ${machine.currency}`],
    [t("slot.inventory.theoretical"), `${formatAmount(locale, machine.theoreticalHoldPercent)} %`],
    [t("slot.inventory.lastRead"), formatDateTime(locale, machine.lastReadAt)],
    [t("slot.inventory.lastMeters"), meters ? `${t("slot.field.coinIn")} ${formatAmount(locale, meters.coinIn)} · ${t("slot.field.coinOut")} ${formatAmount(locale, meters.coinOut)} · ${t("slot.field.drop")} ${formatAmount(locale, meters.drop)}` : t("slot.inventory.noReading")],
  ];
  return (
    <dl className="props">
      {rows.map(([label, value], i) => (
        <div key={i} className="props-row">
          <dt>{label}</dt>
          <dd>{value}</dd>
        </div>
      ))}
    </dl>
  );
}

function InventoryContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const router = useRouter();
  const [token, setToken] = useState(0);
  const [text, setText] = useState("");
  const [currency, setCurrency] = useState("");
  const [detailId, setDetailId] = useState<string | null>(null);
  const [defining, setDefining] = useState(false);
  const machines = useSlotMachines(token);
  const rows = useMemo(() => filterMachines(machines.data, text, currency), [machines.data, text, currency]);
  const selected = machines.data?.find((m) => m.machineId === detailId);
  const canCorrect = policy.can(SCREEN_INVENTORY, "request_correction") || policy.can(SCREEN_INVENTORY, "approve_correction");

  return (
    <Page
      title={t("slot.title.inventory")}
      meta={machines.data ? t("common.records", { count: rows.length }) : null}
      actions={
        <>
          {canCorrect ? (
            <Button icon="list" onClick={() => router.push(routes.slotCorrections)}>
              {t("slot.inventory.corrections")}
            </Button>
          ) : null}
          {policy.can(SCREEN_INVENTORY, "define") ? (
            <Button icon="add" onClick={() => setDefining(true)}>{t("slot.inventory.define")}</Button>
          ) : null}
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={machines.error} />
      <p className="info-note">{t("slot.inventory.hint")}</p>
      <Section flush>
        <div className="grid-filter">
          <TextField label={t("common.search")} type="search" value={text} onChange={(e) => setText(e.target.value)} placeholder={t("slot.inventory.search")} autoComplete="off" />
          <SelectField label={t("slot.inventory.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {CURRENCIES.map((c) => (
              <option key={c} value={c}>{c}</option>
            ))}
          </SelectField>
        </div>
        <DataGrid<SlotMachine>
          label={t("slot.title.inventory")}
          rows={rows}
          loading={machines.loading}
          rowKey={(m) => m.machineId}
          columns={[
            { key: "asset", header: t("slot.inventory.assetNumber"), cell: (m) => <strong>{m.assetNumber}</strong> },
            { key: "location", header: t("slot.inventory.location"), cell: (m) => m.location },
            { key: "model", header: t("slot.inventory.model"), cell: (m) => `${m.brand} · ${m.model}` },
            { key: "denom", header: t("slot.inventory.denomination"), align: "end", cell: (m) => <Amount value={m.denomination} /> },
            { key: "currency", header: t("common.currency"), cell: (m) => m.currency },
            { key: "hold", header: t("slot.inventory.theoretical"), align: "end", cell: (m) => `${formatAmount(locale, m.theoreticalHoldPercent)} %` },
            { key: "lastRead", header: t("slot.inventory.lastRead"), cell: (m) => formatDateTime(locale, m.lastReadAt) },
            { key: "coinIn", header: t("slot.inventory.lastCoinIn"), align: "end", cell: (m) => (m.lastMeters ? <Amount value={m.lastMeters.coinIn} /> : "—") },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (m) => (
                <Button size="small" onClick={() => setDetailId(m.machineId)}>
                  {t("slot.inventory.detail")}
                </Button>
              ),
            },
          ]}
        />
      </Section>

      <OperationDialog
        open={detailId !== null}
        title={selected ? `${t("slot.inventory.detailTitle")}: ${selected.assetNumber}` : t("slot.inventory.detailTitle")}
        onClose={() => setDetailId(null)}
      >
        {detailId ? <MachineDetail machineId={detailId} /> : null}
      </OperationDialog>

      <OperationDialog open={defining} title={t("slot.inventory.define")} onClose={() => setDefining(false)}>
        {defining ? (
          <DefineMachineForm
            onCancel={() => setDefining(false)}
            onDone={() => {
              setDefining(false);
              setToken((n) => n + 1);
            }}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function SlotInventoryPage() {
  return (
    <ScreenGuard screen={SCREEN_INVENTORY}>
      <InventoryContent />
    </ScreenGuard>
  );
}
