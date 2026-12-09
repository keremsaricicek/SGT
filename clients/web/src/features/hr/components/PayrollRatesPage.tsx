"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
import { newRequestId } from "@/shared/format/decimal";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHrGapService } from "../api/hrGapService";
import type { PayrollRatesView, RatesDraft } from "../api/hrGapService";
import { HR_STATUSES } from "./LeavesPage";
import { SCREEN_PAYROLL_RATES } from "./screens";

const NUMBER = /^\d{1,4}(\.\d{1,4})?$/;
const FIELDS = ["overtimeMultiplier", "incomeTaxPercent", "employeeSocialPercent", "employerSocialPercent", "monthlyHoursDivisor", "maxAdvancePercent"] as const;
type NumericField = (typeof FIELDS)[number];

function emptyDraft(): RatesDraft {
  return { requestId: newRequestId(), overtimeMultiplier: "1.5", incomeTaxPercent: "", employeeSocialPercent: "", employerSocialPercent: "", monthlyHoursDivisor: "225", troncTaxable: false, maxAdvancePercent: "50" };
}

function ProposeForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [draft, setDraft] = useState<RatesDraft>(emptyDraft);
  const set = (key: NumericField, value: string) => setDraft((d) => ({ ...d, [key]: value }));
  const valid = FIELDS.every((k) => NUMBER.test(draft[k].trim()));
  return (
    <OperationForm
      submitLabel={t("hr.gap.rates.propose")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (valid ? (api) => createHrGapService(api).proposeRates({ ...draft }, reasonCode) : null)}
    >
      <p className="info-note span-all">{t("hr.gap.rates.hint")}</p>
      {FIELDS.map((k) => (
        <TextField key={k} label={t(`hr.gap.rates.${k}`)} inputMode="decimal" value={draft[k]} onChange={(e) => set(k, e.target.value)} required />
      ))}
      <label className="field">
        <span>{t("hr.gap.rates.troncTaxable")}</span>
        <input type="checkbox" checked={draft.troncTaxable} onChange={(e) => setDraft((d) => ({ ...d, troncTaxable: e.target.checked }))} />
      </label>
    </OperationForm>
  );
}

function RatesContent() {
  const { t, locale } = useI18n();
  const [status, setStatus] = useState("");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const active = useApiQuery(`hr/payroll/rates/active#${token}`, (api) => createHrGapService(api).activeRates());
  const list = useCursorList<PayrollRatesView>(`hr/payroll/rates?${status}#${token}`, (api, cursor) => createHrGapService(api).payrollRates(status, cursor));
  const reload = () => setToken((n) => n + 1);
  const activeRates = active.data?.rates;
  return (
    <Page title={t("hr.gap.rates.title")} actions={<Can screen={SCREEN_PAYROLL_RATES} action="propose"><Button icon="add" onClick={() => setOpen(true)}>{t("hr.gap.rates.propose")}</Button></Can>}>
      <ProblemAlert error={active.error ?? list.error} />
      <Section title={t("hr.gap.rates.active")} flush>
        <dl className="props">
          {activeRates ? (
            FIELDS.map((k) => (
              <div key={k}><dt>{t(`hr.gap.rates.${k}`)}</dt><dd>{activeRates[k]}</dd></div>
            ))
          ) : (
            <div><dt>{t("hr.gap.rates.active")}</dt><dd>{t("hr.gap.rates.none")}</dd></div>
          )}
        </dl>
      </Section>
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {HR_STATUSES.map((s) => (
              <option key={s} value={s}>{t(`status.${s}`)}</option>
            ))}
          </SelectField>
        </div>
        <DataGrid<PayrollRatesView>
          label={t("hr.gap.rates.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(r) => r.id}
          columns={[
            { key: "at", header: t("common.date"), cell: (r) => formatDate(locale, r.requestedAt) },
            { key: "overtime", header: t("hr.gap.rates.overtimeMultiplier"), align: "end", cell: (r) => r.rates.overtimeMultiplier },
            { key: "tax", header: t("hr.gap.rates.incomeTaxPercent"), align: "end", cell: (r) => r.rates.incomeTaxPercent },
            { key: "emp", header: t("hr.gap.rates.employeeSocialPercent"), align: "end", cell: (r) => r.rates.employeeSocialPercent },
            { key: "er", header: t("hr.gap.rates.employerSocialPercent"), align: "end", cell: (r) => r.rates.employerSocialPercent },
            { key: "status", header: t("common.status"), cell: (r) => <StatusBadge status={r.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (r) =>
                r.status === "Pending" ? (
                  <Can screen={SCREEN_PAYROLL_RATES} action="approve">
                    <span className="row-actions">
                      <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createHrGapService(api).decideRates(r.id, true, rc)} onDone={reload} />
                      <ActionButton label={t("common.reject")} call={(rc) => (api) => createHrGapService(api).decideRates(r.id, false, rc)} onDone={reload} />
                    </span>
                  </Can>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("hr.gap.rates.propose")} onClose={() => setOpen(false)}>
        <ProposeForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function PayrollRatesPage() {
  return (
    <ScreenGuard screen={SCREEN_PAYROLL_RATES}>
      <RatesContent />
    </ScreenGuard>
  );
}
