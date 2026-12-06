"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { parsePositiveAmount, CURRENCIES } from "@/shared/format/decimal";
import { formatDate } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHrService } from "../api/hrService";
import type { AdvanceView, DeductionView, PayrollLineView, PayrollRunView } from "../api/hrService";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { SCREEN_ADVANCES, SCREEN_DEDUCTIONS, SCREEN_PAYROLL } from "./screens";
import { HR_STATUSES } from "./LeavesPage";
import { EmployeePicker } from "./EmployeePicker";
import { useEmployeeNames } from "../hooks/useHr";

function AdvanceForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const now = new Date();
  const [employeeId, setEmployeeId] = useState("");
  const [amount, setAmount] = useState("");
  const [installments, setInstallments] = useState("1");
  const [firstYear, setFirstYear] = useState(String(now.getFullYear()));
  const [firstMonth, setFirstMonth] = useState(String(now.getMonth() + 1));
  const requestId = useRequestId(JSON.stringify([employeeId, amount, installments, firstYear, firstMonth]));
  return (
    <OperationForm
      submitLabel={t("hr.advance.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        return value && employeeId.trim()
          ? (api) =>
              createHrService(api).requestAdvance({
                requestId,
                employeeId: employeeId.trim(),
                amount: value,
                installments: Number(installments),
                firstYear: Number(firstYear),
                firstMonth: Number(firstMonth),
                reasonCode,
              })
          : null;
      }}
    >
      <EmployeePicker value={employeeId} onChange={setEmployeeId} required />
      <TextField label={t("common.amount")} inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} required />
      <TextField label={t("hr.advance.installments")} inputMode="numeric" value={installments} onChange={(e) => setInstallments(e.target.value)} required />
      <TextField label={t("hr.period.year")} inputMode="numeric" value={firstYear} onChange={(e) => setFirstYear(e.target.value)} required />
      <TextField label={t("hr.period.month")} inputMode="numeric" value={firstMonth} onChange={(e) => setFirstMonth(e.target.value)} required />
    </OperationForm>
  );
}

function DeductionForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const now = new Date();
  const [employeeId, setEmployeeId] = useState("");
  const [currency, setCurrency] = useState("TRY");
  const [amount, setAmount] = useState("");
  const [year, setYear] = useState(String(now.getFullYear()));
  const [month, setMonth] = useState(String(now.getMonth() + 1));
  const [text, setText] = useState("");
  const requestId = useRequestId(JSON.stringify([employeeId, currency, amount, year, month, text]));
  return (
    <OperationForm
      submitLabel={t("hr.deduction.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        return value && employeeId.trim() && text.trim()
          ? (api) => createHrService(api).requestDeduction({ requestId, employeeId: employeeId.trim(), currency, amount: value, year: Number(year), month: Number(month), label: text.trim(), reasonCode })
          : null;
      }}
    >
      <EmployeePicker value={employeeId} onChange={setEmployeeId} required />
      <SelectField label={t("common.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)} required>
        {CURRENCIES.map((c) => (
          <option key={c}>{c}</option>
        ))}
      </SelectField>
      <TextField label={t("common.amount")} inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} required />
      <TextField label={t("hr.period.year")} inputMode="numeric" value={year} onChange={(e) => setYear(e.target.value)} required />
      <TextField label={t("hr.period.month")} inputMode="numeric" value={month} onChange={(e) => setMonth(e.target.value)} required />
      <TextField label={t("hr.deduction.label")} value={text} onChange={(e) => setText(e.target.value)} required />
    </OperationForm>
  );
}

function RunForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const now = new Date();
  const [year, setYear] = useState(String(now.getFullYear()));
  const [month, setMonth] = useState(String(now.getMonth() + 1));
  const requestId = useRequestId(JSON.stringify([year, month]));
  return (
    <OperationForm
      submitLabel={t("hr.payroll.create")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (api) => createHrService(api).createPayrollRun({ requestId, year: Number(year), month: Number(month), reasonCode })}
    >
      <TextField label={t("hr.period.year")} inputMode="numeric" value={year} onChange={(e) => setYear(e.target.value)} required />
      <TextField label={t("hr.period.month")} inputMode="numeric" value={month} onChange={(e) => setMonth(e.target.value)} required />
    </OperationForm>
  );
}

function LinesDialog({ run, onClose }: { run: PayrollRunView | null; onClose: () => void }) {
  const { t } = useI18n();
  const lines = useCursorList<PayrollLineView>(run ? `hr/payroll/${run.id}/lines` : null, (api, cursor) => createHrService(api).payrollLines(run?.id ?? "", cursor));
  return (
    <OperationDialog open={run !== null} title={t("hr.payroll.lines")} onClose={onClose}>
      <ProblemAlert error={lines.error} />
      <DataGrid<PayrollLineView>
        label={t("hr.payroll.lines")}
        rows={lines.items}
        loading={lines.loading}
        rowKey={(x) => x.employeeId}
        density="compact"
        columns={[
          { key: "no", header: t("hr.employee.number"), cell: (x) => x.employeeNumber },
          { key: "gross", header: t("hr.payroll.gross"), align: "end", cell: (x) => <Amount value={x.gross} /> },
          { key: "adv", header: t("hr.payroll.advance"), align: "end", cell: (x) => <Amount value={x.advanceDeduction} /> },
          { key: "net", header: t("hr.payroll.net"), align: "end", cell: (x) => <Amount value={x.net} /> },
        ]}
      />
      <LoadMore show={lines.hasMore} pending={lines.loadingMore} onClick={() => void lines.loadMore()} />
    </OperationDialog>
  );
}

function CompensationContent() {
  const { t, locale } = useI18n();
  const nameOf = useEmployeeNames();
  const [advStatus, setAdvStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const [dialog, setDialog] = useState<"advance" | "deduction" | "run" | null>(null);
  const [lines, setLines] = useState<PayrollRunView | null>(null);
  const advances = useCursorList<AdvanceView>(`hr/advances?${advStatus}#${token}`, (api, cursor) => createHrService(api).advances(advStatus, cursor));
  const deductions = useCursorList<DeductionView>(`hr/deductions?${advStatus}#${token}`, (api, cursor) => createHrService(api).deductions(advStatus, cursor));
  const runs = useCursorList<PayrollRunView>(`hr/payroll/runs#${token}`, (api, cursor) => createHrService(api).payrollRuns("", cursor));
  const reload = () => setToken((n) => n + 1);
  return (
    <Page title={t("screen.hr.payroll")}>
      <ProblemAlert error={advances.error ?? deductions.error ?? runs.error} />
      <Section flush title={t("screen.hr.payroll")} aside={<Can screen={SCREEN_PAYROLL} action="create"><Button size="small" icon="add" onClick={() => setDialog("run")}>{t("hr.payroll.create")}</Button></Can>}>
        <DataGrid<PayrollRunView>
          label={t("screen.hr.payroll")}
          rows={runs.items}
          loading={runs.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "period", header: t("hr.period.title"), cell: (x) => `${x.year}-${String(x.month).padStart(2, "0")}` },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            { key: "by", header: t("common.requestedBy"), cell: (x) => x.requestedBy.slice(0, 8) },
            { key: "paid", header: t("hr.payroll.paidAt"), cell: (x) => formatDate(locale, x.paidAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => (
                <Can screen={SCREEN_PAYROLL} action="approve">
                  <span className="row-actions">
                    <Button size="small" onClick={() => setLines(x)}>{t("hr.payroll.lines")}</Button>
                    {x.status === "Pending" ? (
                      <>
                        <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createHrService(api).decidePayrollRun(x.id, true, rc)} onDone={reload} />
                        <ActionButton label={t("common.reject")} call={(rc) => (api) => createHrService(api).decidePayrollRun(x.id, false, rc)} onDone={reload} />
                      </>
                    ) : null}
                    {x.status === "Approved" ? (
                      <Can screen={SCREEN_PAYROLL} action="pay">
                        <ActionButton label={t("hr.payroll.pay")} variant="primary" call={(rc) => (api) => createHrService(api).payPayrollRun(x.id, rc)} onDone={reload} />
                      </Can>
                    ) : null}
                  </span>
                </Can>
              ),
            },
          ]}
        />
        <LoadMore show={runs.hasMore} pending={runs.loadingMore} onClick={() => void runs.loadMore()} />
      </Section>
      <Section flush title={t("screen.hr.advances")} aside={<Can screen={SCREEN_ADVANCES} action="request"><Button size="small" icon="add" onClick={() => setDialog("advance")}>{t("hr.advance.request")}</Button></Can>}>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={advStatus} onChange={(e) => setAdvStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {HR_STATUSES.map((s) => (
              <option key={s} value={s}>{t(`status.${s}`)}</option>
            ))}
          </SelectField>
        </div>
        <DataGrid<AdvanceView>
          label={t("screen.hr.advances")}
          rows={advances.items}
          loading={advances.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "emp", header: t("hr.employee.pick"), cell: (x) => nameOf(x.employeeId) },
            { key: "amount", header: t("common.amount"), align: "end", cell: (x) => <><span className="muted">{x.currency}</span> <Amount value={x.amount} /></> },
            { key: "inst", header: t("hr.advance.installments"), align: "end", cell: (x) => x.installments },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) =>
                x.status === "Pending" ? (
                  <Can screen={SCREEN_ADVANCES} action="approve">
                    <span className="row-actions">
                      <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createHrService(api).decideAdvance(x.id, true, rc)} onDone={reload} />
                      <ActionButton label={t("common.reject")} call={(rc) => (api) => createHrService(api).decideAdvance(x.id, false, rc)} onDone={reload} />
                    </span>
                  </Can>
                ) : null,
            },
          ]}
        />
        <LoadMore show={advances.hasMore} pending={advances.loadingMore} onClick={() => void advances.loadMore()} />
      </Section>
      <Section flush title={t("screen.hr.deductions")} aside={<Can screen={SCREEN_DEDUCTIONS} action="request"><Button size="small" icon="add" onClick={() => setDialog("deduction")}>{t("hr.deduction.request")}</Button></Can>}>
        <DataGrid<DeductionView>
          label={t("screen.hr.deductions")}
          rows={deductions.items}
          loading={deductions.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "emp", header: t("hr.employee.pick"), cell: (x) => nameOf(x.employeeId) },
            { key: "label", header: t("hr.deduction.label"), cell: (x) => x.label },
            { key: "amount", header: t("common.amount"), align: "end", cell: (x) => <><span className="muted">{x.currency}</span> <Amount value={x.amount} /></> },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) =>
                x.status === "Pending" ? (
                  <Can screen={SCREEN_DEDUCTIONS} action="approve">
                    <span className="row-actions">
                      <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createHrService(api).decideDeduction(x.id, true, rc)} onDone={reload} />
                      <ActionButton label={t("common.reject")} call={(rc) => (api) => createHrService(api).decideDeduction(x.id, false, rc)} onDone={reload} />
                    </span>
                  </Can>
                ) : null,
            },
          ]}
        />
        <LoadMore show={deductions.hasMore} pending={deductions.loadingMore} onClick={() => void deductions.loadMore()} />
      </Section>
      <OperationDialog open={dialog === "advance"} title={t("hr.advance.request")} onClose={() => setDialog(null)}>
        <AdvanceForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); reload(); }} />
      </OperationDialog>
      <OperationDialog open={dialog === "deduction"} title={t("hr.deduction.request")} onClose={() => setDialog(null)}>
        <DeductionForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); reload(); }} />
      </OperationDialog>
      <OperationDialog open={dialog === "run"} title={t("hr.payroll.create")} onClose={() => setDialog(null)}>
        <RunForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); reload(); }} />
      </OperationDialog>
      <LinesDialog run={lines} onClose={() => setLines(null)} />
    </Page>
  );
}

export function CompensationPage() {
  return (
    <ScreenGuard screen={SCREEN_PAYROLL}>
      <CompensationContent />
    </ScreenGuard>
  );
}
