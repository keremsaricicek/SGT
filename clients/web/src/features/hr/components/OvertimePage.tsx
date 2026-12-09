"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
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
import { createHrService } from "../api/hrService";
import type { OvertimeView } from "../api/hrService";
import { useOvertime, useEmployeeNames } from "../hooks/useHr";
import { HR_STATUSES } from "./LeavesPage";
import { SCREEN_OVERTIME } from "./screens";
import { EmployeePicker } from "./EmployeePicker";

function RequestOvertimeForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [employeeId, setEmployeeId] = useState("");
  const [workDate, setWorkDate] = useState("");
  const [minutes, setMinutes] = useState("");
  const requestId = useRequestId(JSON.stringify([employeeId, workDate, minutes]));
  return (
    <OperationForm
      submitLabel={t("hr.overtime.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const count = Number(minutes);
        return employeeId.trim() && workDate && Number.isInteger(count) && count > 0
          ? (api) => createHrService(api).requestOvertime({ requestId, employeeId: employeeId.trim(), workDate, minutes: String(count), reasonCode })
          : null;
      }}
    >
      <EmployeePicker value={employeeId} onChange={setEmployeeId} required />
      <TextField label={t("hr.overtime.workDate")} type="date" value={workDate} onChange={(e) => setWorkDate(e.target.value)} required />
      <TextField label={t("hr.overtime.minutes")} type="number" min={1} step={1} value={minutes} onChange={(e) => setMinutes(e.target.value)} required />
    </OperationForm>
  );
}

function OvertimeContent() {
  const { t, locale } = useI18n();
  const nameOf = useEmployeeNames();
  const [status, setStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useOvertime(status, token);
  const reload = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("screen.hr.overtime")}
      actions={
        <Can screen={SCREEN_OVERTIME} action="request">
          <Button size="small" icon="add" onClick={() => setOpen(true)}>{t("hr.overtime.request")}</Button>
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
        <DataGrid<OvertimeView>
          label={t("screen.hr.overtime")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "emp", header: t("hr.employee.pick"), cell: (x) => nameOf(x.employeeId) },
            { key: "date", header: t("hr.overtime.workDate"), cell: (x) => formatDate(locale, x.workDate) },
            { key: "min", header: t("hr.overtime.minutes"), align: "end", cell: (x) => String(x.minutes) },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) =>
                x.status === "Pending" ? (
                  <Can screen={SCREEN_OVERTIME} action="approve">
                    <span className="row-actions">
                      <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createHrService(api).decideOvertime(x.id, true, rc)} onDone={reload} />
                      <ActionButton label={t("common.reject")} call={(rc) => (api) => createHrService(api).decideOvertime(x.id, false, rc)} onDone={reload} />
                    </span>
                  </Can>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("hr.overtime.request")} onClose={() => setOpen(false)}>
        <RequestOvertimeForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function OvertimePage() {
  return (
    <ScreenGuard screen={SCREEN_OVERTIME}>
      <OvertimeContent />
    </ScreenGuard>
  );
}
