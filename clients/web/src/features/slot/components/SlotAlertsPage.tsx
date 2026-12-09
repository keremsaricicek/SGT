"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createSlotService } from "../api/slotService";
import type { SlotAlert } from "../api/slotService";
import { useAssetNumbers, useSlotMachines } from "../hooks/useSlot";
import { SCREEN_ALERTS } from "../screens";

function AcknowledgeForm({ alert, onCancel, onDone }: { alert: SlotAlert; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  return (
    <OperationForm
      submitLabel={t("slot.alerts.acknowledge")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (api) => createSlotService(api).acknowledgeAlert(alert.alertId, reasonCode)}
    />
  );
}

function AlertsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [token, setToken] = useState(0);
  const [openOnly, setOpenOnly] = useState(true);
  const [acking, setAcking] = useState<SlotAlert | null>(null);
  const machines = useSlotMachines(token);
  const names = useAssetNumbers(machines.data);
  const alerts = useApiQuery(`slot/alerts/${openOnly}#${token}`, (api) => createSlotService(api).alerts(openOnly));
  const refresh = () => setToken((n) => n + 1);

  return (
    <Page
      title={t("slot.title.alerts")}
      meta={alerts.data ? t("common.records", { count: alerts.data.length }) : null}
      actions={<Button icon="refresh" onClick={refresh}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={alerts.error ?? machines.error} />
      <p className="info-note">{t("slot.alerts.hint")}</p>
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("slot.maintenance.state")} value={openOnly ? "open" : "all"} onChange={(e) => setOpenOnly(e.target.value === "open")}>
            <option value="open">{t("slot.alerts.openOnly")}</option>
            <option value="all">{t("common.all")}</option>
          </SelectField>
        </div>
        <DataGrid<SlotAlert>
          label={t("slot.title.alerts")}
          rows={alerts.data}
          loading={alerts.loading}
          rowKey={(a) => a.alertId}
          columns={[
            { key: "machine", header: t("slot.field.machine"), cell: (a) => <strong>{names.get(a.machineId) ?? "—"}</strong> },
            { key: "kind", header: t("slot.alerts.kind"), cell: (a) => (KIND_KEYS[a.kind] ? t(KIND_KEYS[a.kind] as "slot.alert.MeterDecrease") : a.kind) },
            { key: "detail", header: t("slot.alerts.detail"), cell: (a) => a.detail },
            { key: "raised", header: t("slot.alerts.raised"), cell: (a) => formatDateTime(locale, a.raisedAt) },
            {
              key: "state",
              header: t("common.status"),
              cell: (a) =>
                a.acknowledgedAt ? (
                  <Badge>{t("slot.alerts.seenAt", { at: formatDateTime(locale, a.acknowledgedAt) })}</Badge>
                ) : (
                  <Badge tone="warning">{t("slot.alerts.open")}</Badge>
                ),
            },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (a) =>
                a.acknowledgedAt === null && policy.can(SCREEN_ALERTS, "acknowledge") ? (
                  <Button size="small" onClick={() => setAcking(a)}>
                    {t("slot.alerts.acknowledge")}
                  </Button>
                ) : null,
            },
          ]}
        />
      </Section>

      <OperationDialog open={acking !== null} title={t("slot.alerts.acknowledgeTitle")} onClose={() => setAcking(null)}>
        {acking ? (
          <AcknowledgeForm
            alert={acking}
            onCancel={() => setAcking(null)}
            onDone={() => {
              setAcking(null);
              refresh();
            }}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

const KIND_KEYS: Partial<Record<string, "slot.alert.MeterDecrease">> = { MeterDecrease: "slot.alert.MeterDecrease" };

export function SlotAlertsPage() {
  return (
    <ScreenGuard screen={SCREEN_ALERTS}>
      <AlertsContent />
    </ScreenGuard>
  );
}
