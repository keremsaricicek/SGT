"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { newRequestId } from "@/shared/format/decimal";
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
import type { SlotIncident, SlotIncidentKind, SlotMachine } from "../api/slotService";
import { useAssetNumbers, useSlotMachines } from "../hooks/useSlot";
import { SCREEN_MAINTENANCE } from "../screens";
import { MachineSelectField } from "./MachineSelectField";

const KINDS: readonly SlotIncidentKind[] = ["Fault", "Maintenance"];

function OpenIncidentForm({ machines, onCancel, onDone }: { machines: readonly SlotMachine[] | undefined; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [machineId, setMachineId] = useState("");
  const [kind, setKind] = useState<SlotIncidentKind>("Fault");
  const [description, setDescription] = useState("");
  const [reference] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("slot.maintenance.open")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const machine = (machines ?? []).find((m) => m.machineId === machineId);
        const text = description.trim();
        if (!machine || text.length === 0 || text.length > 500) return null;
        return (api) => createSlotService(api).openIncident(machine.assetNumber, kind, text, reference, reasonCode);
      }}
    >
      <MachineSelectField machines={machines} value={machineId} onChange={setMachineId} required />
      <SelectField label={t("slot.field.kind")} value={kind} onChange={(e) => setKind(e.target.value as SlotIncidentKind)} required>
        {KINDS.map((k) => (
          <option key={k} value={k}>{t(`slot.kind.${k}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("slot.field.description")} value={description} onChange={(e) => setDescription(e.target.value)} required maxLength={500} />
    </OperationForm>
  );
}

function CloseIncidentForm({ incident, onCancel, onDone }: { incident: SlotIncident; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [resolution, setResolution] = useState("");
  return (
    <OperationForm
      submitLabel={t("slot.maintenance.close")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const text = resolution.trim();
        if (text.length === 0 || text.length > 500) return null;
        return (api) => createSlotService(api).closeIncident(incident.incidentId, text, reasonCode);
      }}
    >
      <TextField label={t("slot.maintenance.resolution")} value={resolution} onChange={(e) => setResolution(e.target.value)} required maxLength={500} />
    </OperationForm>
  );
}

function MaintenanceContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [token, setToken] = useState(0);
  const [machineId, setMachineId] = useState("");
  const [openOnly, setOpenOnly] = useState(true);
  const [active, setActive] = useState<{ kind: "open" } | { kind: "close"; incident: SlotIncident } | null>(null);
  const machines = useSlotMachines(token);
  const names = useAssetNumbers(machines.data);
  const incidents = useApiQuery(`slot/incidents/${openOnly}/${machineId}#${token}`, (api) =>
    createSlotService(api).incidents(openOnly, machineId || null),
  );
  const close = () => setActive(null);
  const refresh = () => setToken((n) => n + 1);

  return (
    <Page
      title={t("slot.title.maintenance")}
      meta={incidents.data ? t("common.records", { count: incidents.data.length }) : null}
      actions={
        <>
          {policy.can(SCREEN_MAINTENANCE, "open") ? (
            <Button icon="add" onClick={() => setActive({ kind: "open" })}>{t("slot.maintenance.open")}</Button>
          ) : null}
          <Button icon="refresh" onClick={refresh}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={incidents.error ?? machines.error} />
      <Section flush>
        <div className="grid-filter">
          <MachineSelectField machines={machines.data} value={machineId} onChange={setMachineId} allowAll label={t("slot.field.machine")} />
          <SelectField label={t("slot.maintenance.state")} value={openOnly ? "open" : "all"} onChange={(e) => setOpenOnly(e.target.value === "open")}>
            <option value="open">{t("slot.maintenance.openOnly")}</option>
            <option value="all">{t("common.all")}</option>
          </SelectField>
        </div>
        <DataGrid<SlotIncident>
          label={t("slot.title.maintenance")}
          rows={incidents.data}
          loading={incidents.loading}
          rowKey={(i) => i.incidentId}
          columns={[
            { key: "machine", header: t("slot.field.machine"), cell: (i) => <strong>{names.get(i.machineId) ?? "—"}</strong> },
            { key: "kind", header: t("slot.field.kind"), cell: (i) => (KINDS.includes(i.kind as SlotIncidentKind) ? t(`slot.kind.${i.kind as SlotIncidentKind}`) : i.kind) },
            { key: "desc", header: t("slot.field.description"), cell: (i) => i.description },
            { key: "opened", header: t("slot.maintenance.openedAt"), cell: (i) => formatDateTime(locale, i.openedAt) },
            {
              key: "state",
              header: t("common.status"),
              cell: (i) => (i.closedAt ? <Badge>{t("slot.maintenance.closed")}</Badge> : <Badge tone="warning">{t("slot.maintenance.open")}</Badge>),
            },
            { key: "resolution", header: t("slot.maintenance.resolution"), cell: (i) => i.resolution ?? "—" },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (i) =>
                i.closedAt === null && policy.can(SCREEN_MAINTENANCE, "close") ? (
                  <Button size="small" onClick={() => setActive({ kind: "close", incident: i })}>
                    {t("slot.maintenance.close")}
                  </Button>
                ) : null,
            },
          ]}
        />
      </Section>

      <OperationDialog open={active?.kind === "open"} title={t("slot.maintenance.openTitle")} onClose={close}>
        {active?.kind === "open" ? <OpenIncidentForm machines={machines.data} onCancel={close} onDone={() => { close(); refresh(); }} /> : null}
      </OperationDialog>
      <OperationDialog open={active?.kind === "close"} title={t("slot.maintenance.closeTitle")} onClose={close}>
        {active?.kind === "close" ? (
          <CloseIncidentForm incident={active.incident} onCancel={close} onDone={() => { close(); refresh(); }} />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function SlotMaintenancePage() {
  return (
    <ScreenGuard screen={SCREEN_MAINTENANCE}>
      <MaintenanceContent />
    </ScreenGuard>
  );
}
