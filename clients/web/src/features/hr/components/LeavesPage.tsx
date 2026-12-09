"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { label } from "@/shared/i18n/dynamicLabel";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHrService } from "../api/hrService";
import type { LeaveView } from "../api/hrService";
import { useLeaves, useEmployeeNames } from "../hooks/useHr";
import { SCREEN_LEAVE } from "./screens";
import { EmployeePicker } from "./EmployeePicker";

export const LEAVE_KINDS = ["Annual", "Sick", "Unpaid", "Other"] as const;
export const HR_STATUSES = ["Pending", "Approved", "Rejected"] as const;

function RequestLeaveForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [employeeId, setEmployeeId] = useState("");
  const [kind, setKind] = useState<string>(LEAVE_KINDS[0]);
  const [startDate, setStartDate] = useState("");
  const [endDate, setEndDate] = useState("");
  const requestId = useRequestId(JSON.stringify([employeeId, kind, startDate, endDate]));
  return (
    <OperationForm
      submitLabel={t("hr.leave.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        employeeId.trim() && startDate && endDate && endDate >= startDate
          ? (api) => createHrService(api).requestLeave({ requestId, employeeId: employeeId.trim(), kind, startDate, endDate, reasonCode })
          : null
      }
    >
      <EmployeePicker value={employeeId} onChange={setEmployeeId} required />
      <SelectField label={t("hr.leave.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {LEAVE_KINDS.map((k) => (
          <option key={k} value={k}>{t(`hr.leave.kind.${k}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("common.from")} type="date" value={startDate} onChange={(e) => setStartDate(e.target.value)} required />
      <TextField label={t("common.to")} type="date" value={endDate} onChange={(e) => setEndDate(e.target.value)} required />
    </OperationForm>
  );
}

function LeavesContent() {
  const { t, locale } = useI18n();
  const nameOf = useEmployeeNames();
  const [status, setStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useLeaves(status, token);
  const reload = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("screen.hr.leave")}
      actions={
        <Can screen={SCREEN_LEAVE} action="request">
          <Button size="small" icon="add" onClick={() => setOpen(true)}>{t("hr.leave.request")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {HR_STATUSES.map((s) => (
              <option key={s} value={s}>{t(`status.${s}`)}</option>
            ))}
          </SelectField>
        </div>
        <DataGrid<LeaveView>
          label={t("screen.hr.leave")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "emp", header: t("hr.employee.pick"), cell: (x) => nameOf(x.employeeId) },
            { key: "kind", header: t("hr.leave.kind"), cell: (x) => label(t, `hr.leave.kind.${x.kind}`) },
            { key: "start", header: t("common.from"), cell: (x) => formatDate(locale, x.startDate) },
            { key: "end", header: t("common.to"), cell: (x) => formatDate(locale, x.endDate) },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) =>
                x.status === "Pending" ? (
                  <Can screen={SCREEN_LEAVE} action="approve">
                    <span className="row-actions">
                      <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createHrService(api).decideLeave(x.id, true, rc)} onDone={reload} />
                      <ActionButton label={t("common.reject")} call={(rc) => (api) => createHrService(api).decideLeave(x.id, false, rc)} onDone={reload} />
                    </span>
                  </Can>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("hr.leave.request")} onClose={() => setOpen(false)}>
        <RequestLeaveForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function LeavesPage() {
  return (
    <ScreenGuard screen={SCREEN_LEAVE}>
      <LeavesContent />
    </ScreenGuard>
  );
}
