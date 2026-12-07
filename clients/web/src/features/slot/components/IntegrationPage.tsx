"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { createSlotOpsService, VENDOR_SOURCES } from "../api/slotOpsService";
import type { SlotVendorMapping } from "../api/slotOpsService";
import { useSlotMachines } from "../hooks/useSlot";
import { SCREEN_INTEGRATION } from "../screens";
import type { SlotMachine } from "../api/slotService";
import { MachineSelectField } from "./MachineSelectField";

const VENDOR_CODE_MAX = 64;

function MappingForm({ machines, onCancel, onDone }: { machines: readonly SlotMachine[]; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [source, setSource] = useState<string>(VENDOR_SOURCES[0]);
  const [vendorMachineId, setVendorMachineId] = useState("");
  const [machineId, setMachineId] = useState("");
  return (
    <OperationForm
      submitLabel={t("slot.vendor.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const machine = machines.find((m) => m.machineId === machineId);
        const code = vendorMachineId.trim();
        if (!machine || code.length === 0 || code.length > VENDOR_CODE_MAX) return null;
        return (api) => createSlotOpsService(api).defineVendorMapping(source, code, machine.assetNumber, reasonCode);
      }}
    >
      <SelectField label={t("slot.vendor.source")} value={source} onChange={(e) => setSource(e.target.value)} required>
        {VENDOR_SOURCES.map((s) => (
          <option key={s} value={s}>
            {t(`slot.vendor.source.${s}`)}
          </option>
        ))}
      </SelectField>
      <TextField label={t("slot.vendor.vendorId")} value={vendorMachineId} onChange={(e) => setVendorMachineId(e.target.value)} required maxLength={VENDOR_CODE_MAX} />
      <MachineSelectField machines={machines} value={machineId} onChange={setMachineId} required />
      <p className="hint span-all">{t("slot.vendor.hint")}</p>
    </OperationForm>
  );
}

function IntegrationContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [source, setSource] = useState<string>(VENDOR_SOURCES[0]);
  const [adding, setAdding] = useState(false);
  const machines = useSlotMachines(0);
  const list = useApiQuery(`slot/vendor-mappings#${source}`, (api) => createSlotOpsService(api).vendorMappings(source));
  const close = () => setAdding(false);
  const done = () => {
    close();
    list.reload();
  };
  const canMap = policy.can(SCREEN_INTEGRATION, "map");

  return (
    <Page
      title={t("slot.vendor.title")}
      meta={list.data ? t("common.records", { count: list.data.length }) : null}
      actions={
        <>
          {canMap ? <Button icon="add" onClick={() => setAdding(true)}>{t("slot.vendor.add")}</Button> : null}
          <Button icon="refresh" onClick={() => list.reload()}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? machines.error} />
      <p className="info-note">{t("slot.vendor.note")}</p>
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("slot.vendor.source")} value={source} onChange={(e) => setSource(e.target.value)}>
            {VENDOR_SOURCES.map((s) => (
              <option key={s} value={s}>
                {t(`slot.vendor.source.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<SlotVendorMapping>
          label={t("slot.vendor.title")}
          rows={list.data}
          loading={list.loading}
          rowKey={(m) => `${m.source}:${m.vendorMachineId}`}
          columns={[
            { key: "vendor", header: t("slot.vendor.vendorId"), cell: (m) => <code>{m.vendorMachineId}</code> },
            { key: "asset", header: t("slot.inventory.assetNumber"), cell: (m) => <strong>{m.assetNumber}</strong> },
            { key: "mapped", header: t("slot.vendor.mappedAt"), cell: (m) => formatDateTime(locale, m.mappedAt) },
          ]}
        />
      </Section>

      <OperationDialog open={adding} title={t("slot.vendor.addTitle")} onClose={close}>
        {adding ? <MappingForm machines={machines.data ?? []} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function IntegrationPage() {
  return (
    <ScreenGuard screen={SCREEN_INTEGRATION}>
      <IntegrationContent />
    </ScreenGuard>
  );
}
