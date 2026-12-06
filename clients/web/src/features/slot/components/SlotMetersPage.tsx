"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { SlotMachine } from "../api/slotService";
import { useSlotMachines } from "../hooks/useSlot";
import { SCREEN_METERS } from "../screens";
import { AdjustmentForm, CsvImportForm, ReadingForm } from "./MeterForms";

type Active = { kind: "reading"; machineId: string } | { kind: "csv" } | { kind: "adjust"; machineId: string } | null;

function MetersContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<Active>(null);
  const machines = useSlotMachines(token);
  const canEnter = policy.can(SCREEN_METERS, "enter");
  const close = () => setActive(null);
  const refresh = () => setToken((n) => n + 1);

  return (
    <Page
      title={t("slot.title.meters")}
      meta={machines.data ? t("common.records", { count: machines.data.length }) : null}
      actions={
        <>
          {canEnter ? (
            <Button icon="add" onClick={() => setActive({ kind: "reading", machineId: "" })}>
              {t("slot.reading.enter")}
            </Button>
          ) : null}
          {policy.can(SCREEN_METERS, "import") ? (
            <Button icon="document" onClick={() => setActive({ kind: "csv" })}>
              {t("slot.csv.open")}
            </Button>
          ) : null}
          {policy.can(SCREEN_METERS, "adjust") ? (
            <Button icon="undo" onClick={() => setActive({ kind: "adjust", machineId: "" })}>
              {t("slot.adjust.open")}
            </Button>
          ) : null}
          <Button icon="refresh" onClick={refresh}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={machines.error} />
      <p className="info-note">{t("slot.meters.hint")}</p>
      <Section title={t("slot.meters.machines")} flush>
        <DataGrid<SlotMachine>
          label={t("slot.meters.machines")}
          rows={machines.data}
          loading={machines.loading}
          rowKey={(m) => m.machineId}
          columns={[
            { key: "asset", header: t("slot.inventory.assetNumber"), cell: (m) => <strong>{m.assetNumber}</strong> },
            { key: "location", header: t("slot.inventory.location"), cell: (m) => m.location },
            { key: "lastRead", header: t("slot.inventory.lastRead"), cell: (m) => formatDateTime(locale, m.lastReadAt) },
            { key: "in", header: t("slot.field.coinIn"), align: "end", cell: (m) => (m.lastMeters ? <Amount value={m.lastMeters.coinIn} /> : "—") },
            { key: "out", header: t("slot.field.coinOut"), align: "end", cell: (m) => (m.lastMeters ? <Amount value={m.lastMeters.coinOut} /> : "—") },
            { key: "jackpot", header: t("slot.field.jackpot"), align: "end", cell: (m) => (m.lastMeters ? <Amount value={m.lastMeters.jackpot} /> : "—") },
            { key: "drop", header: t("slot.field.drop"), align: "end", cell: (m) => (m.lastMeters ? <Amount value={m.lastMeters.drop} /> : "—") },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (m) =>
                canEnter ? (
                  <Button size="small" onClick={() => setActive({ kind: "reading", machineId: m.machineId })}>
                    {t("slot.reading.read")}
                  </Button>
                ) : null,
            },
          ]}
        />
      </Section>

      <OperationDialog open={active?.kind === "reading"} title={t("slot.reading.title")} onClose={close}>
        {active?.kind === "reading" ? (
          <ReadingForm machines={machines.data} presetMachineId={active.machineId} onCancel={close} onDone={() => { close(); refresh(); }} />
        ) : null}
      </OperationDialog>

      <OperationDialog open={active?.kind === "adjust"} title={t("slot.adjust.title")} onClose={close}>
        {active?.kind === "adjust" ? (
          <AdjustmentForm machines={machines.data} presetMachineId={active.machineId} onCancel={close} onDone={() => { close(); refresh(); }} />
        ) : null}
      </OperationDialog>

      <OperationDialog open={active?.kind === "csv"} title={t("slot.csv.title")} onClose={close}>
        {active?.kind === "csv" ? <CsvImportForm onCancel={() => { close(); refresh(); }} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function SlotMetersPage() {
  return (
    <ScreenGuard screen={SCREEN_METERS}>
      <MetersContent />
    </ScreenGuard>
  );
}
