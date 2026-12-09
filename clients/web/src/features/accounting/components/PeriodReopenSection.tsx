"use client";

import { useState } from "react";
import { Can, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { newRequestId } from "@/shared/format/decimal";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { StatusBadge } from "@/shared/ui/status";
import { createGovernanceService } from "../api/governanceService";
import type { PeriodReopening } from "../api/governanceService";
import { SCREEN_PERIOD } from "./screens";

const MONTHS = Array.from({ length: 12 }, (_, i) => i + 1);

function ReopenForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const now = new Date();
  const [year, setYear] = useState(String(now.getFullYear()));
  const [month, setMonth] = useState(String(now.getMonth() === 0 ? 12 : now.getMonth()));
  const [requestId] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("acc.reopen.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const y = /^\d{4}$/.test(year.trim()) ? Number(year) : 0;
        return y > 0 ? (api) => createGovernanceService(api).requestReopen(y, Number(month), requestId, reasonCode) : null;
      }}
    >
      <p className="info-note span-all">{t("acc.reopen.hint")}</p>
      <TextField label={t("acc.period.year")} inputMode="numeric" value={year} onChange={(e) => setYear(e.target.value)} required maxLength={4} />
      <SelectField label={t("acc.period.month")} value={month} onChange={(e) => setMonth(e.target.value)} required>
        {MONTHS.map((m) => (
          <option key={m} value={m}>{String(m).padStart(2, "0")}</option>
        ))}
      </SelectField>
    </OperationForm>
  );
}

/** Dönem yeniden açma talepleri: talep (muhasebe.period:reopen) ve dört gözlü onay (reopen_approve). */
export function PeriodReopenSection() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useCursorList<PeriodReopening>(`accounting/period-reopenings#${token}`, (api, cursor) => createGovernanceService(api).reopenings("", cursor).then((p) => ({ items: p.items, nextCursor: p.nextCursor ?? null })));
  const reload = () => setToken((n) => n + 1);
  return (
    <Section
      flush
      title={t("acc.reopen.title")}
      aside={
        <Can screen={SCREEN_PERIOD} action="reopen">
          <Button size="small" icon="add" onClick={() => setOpen(true)}>{t("acc.reopen.request")}</Button>
        </Can>
      }
    >
      <DataGrid<PeriodReopening>
        label={t("acc.reopen.title")}
        rows={list.items}
        loading={list.loading}
        rowKey={(r) => r.id}
        columns={[
          { key: "period", header: t("acc.period.period"), cell: (r) => `${r.year}-${String(r.month).padStart(2, "0")}` },
          { key: "reason", header: t("acc.reopen.reason"), cell: (r) => r.reasonCode },
          { key: "status", header: t("common.status"), cell: (r) => <StatusBadge status={r.status} /> },
          { key: "at", header: t("acc.reopen.requestedAt"), cell: (r) => formatDateTime(locale, r.requestedAt) },
          {
            key: "actions",
            header: <span className="visually-hidden">{t("common.operations")}</span>,
            className: "actions",
            cell: (r) =>
              r.status === "Pending" && policy.can(SCREEN_PERIOD, "reopen_approve") ? (
                <span className="row-actions">
                  <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createGovernanceService(api).decideReopen(r.id, true, rc)} onDone={reload} />
                  <ActionButton label={t("common.reject")} call={(rc) => (api) => createGovernanceService(api).decideReopen(r.id, false, rc)} onDone={reload} />
                </span>
              ) : null,
          },
        ]}
      />
      <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      <OperationDialog open={open} title={t("acc.reopen.request")} onClose={() => setOpen(false)}>
        <ReopenForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Section>
  );
}
