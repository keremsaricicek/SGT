"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { label } from "@/shared/i18n/dynamicLabel";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { INCIDENT_CATEGORIES, INCIDENT_STATUSES } from "../api/surveillanceService";
import type { IncidentFilter, IncidentSummary } from "../api/surveillanceService";
import { useIncidents } from "../hooks/useIncidents";
import { SCREEN_INCIDENTS } from "../screens";
import { IncidentDetail } from "./IncidentDetail";
import { OpenIncidentForm } from "./IncidentForms";

const EMPTY_FILTER: IncidentFilter = { status: "", category: "" };

function SurveillanceContent() {
  const { t, locale } = useI18n();
  const [filter, setFilter] = useState<IncidentFilter>(EMPTY_FILTER);
  const [token, setToken] = useState(0);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [openForm, setOpenForm] = useState(false);
  const list = useIncidents(filter, token);
  const reload = () => setToken((n) => n + 1);

  return (
    <Page
      title={t("surv.title")}
      actions={
        <Can screen={SCREEN_INCIDENTS} action="open">
          <Button icon="add" variant="primary" onClick={() => setOpenForm(true)}>{t("surv.open")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={list.error} />
      <Section>
        <div className="grid-filter">
          <SelectField label={t("surv.filter.status")} value={filter.status} onChange={(e) => setFilter((f) => ({ ...f, status: e.target.value }))}>
            <option value="">{t("common.all")}</option>
            {INCIDENT_STATUSES.map((s) => (
              <option key={s} value={s}>{label(t, `status.${s}`)}</option>
            ))}
          </SelectField>
          <SelectField label={t("surv.filter.category")} value={filter.category} onChange={(e) => setFilter((f) => ({ ...f, category: e.target.value }))}>
            <option value="">{t("common.all")}</option>
            {INCIDENT_CATEGORIES.map((c) => (
              <option key={c} value={c}>{t(`surv.category.${c}`)}</option>
            ))}
          </SelectField>
          <Button icon="refresh" onClick={reload}>{t("common.refresh")}</Button>
        </div>
      </Section>

      <Section flush title={t("surv.list.title")}>
        <DataGrid<IncidentSummary>
          label={t("surv.list.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(i) => i.id}
          rowClassName={(i) => (i.id === selectedId ? "row-selected" : undefined)}
          columns={[
            { key: "occurred", header: t("surv.col.occurred"), className: "tabular", cell: (i) => formatDateTime(locale, i.occurredAt) },
            { key: "title", header: t("surv.col.title"), className: "wrap", cell: (i) => i.title },
            { key: "category", header: t("surv.field.category"), cell: (i) => label(t, `surv.category.${i.category}`) },
            { key: "severity", header: t("surv.col.severity"), cell: (i) => label(t, `surv.severity.${i.severity}`) },
            { key: "location", header: t("surv.col.location"), cell: (i) => i.location },
            { key: "status", header: t("common.status"), cell: (i) => <StatusBadge status={i.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (i) => (
                <Button size="small" onClick={() => setSelectedId(i.id)}>{t("common.details")}</Button>
              ),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>

      {selectedId ? (
        <IncidentDetail id={selectedId} version={token} onChanged={reload} />
      ) : (
        <Section title={t("surv.detail.title")}>
          <p className="muted">{t("surv.detail.empty")}</p>
        </Section>
      )}

      <OperationDialog open={openForm} title={t("surv.openTitle")} onClose={() => setOpenForm(false)}>
        <OpenIncidentForm
          onCancel={() => setOpenForm(false)}
          onDone={() => {
            setOpenForm(false);
            reload();
          }}
        />
      </OperationDialog>
    </Page>
  );
}

export function SurveillancePage() {
  return (
    <ScreenGuard screen={SCREEN_INCIDENTS}>
      <SurveillanceContent />
    </ScreenGuard>
  );
}
