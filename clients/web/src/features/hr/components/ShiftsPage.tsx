"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime, localInputToIso, todayLocal } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { label } from "@/shared/i18n/dynamicLabel";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHrService } from "../api/hrService";
import type { AttendanceView, ShiftView } from "../api/hrService";
import { useAttendance, useShifts } from "../hooks/useHr";
import { SCREEN_SHIFTS } from "./screens";

function PlanShiftForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [employeeId, setEmployeeId] = useState("");
  const [startsAt, setStartsAt] = useState(`${todayLocal()}T08:00`);
  const [endsAt, setEndsAt] = useState(`${todayLocal()}T16:00`);
  const [area, setArea] = useState("");
  const requestId = useRequestId(JSON.stringify([employeeId, startsAt, endsAt, area]));
  return (
    <OperationForm
      submitLabel={t("hr.shift.plan")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const s = localInputToIso(startsAt);
        const e = localInputToIso(endsAt);
        return employeeId.trim() && area.trim() && s && e && s < e
          ? (api) => createHrService(api).planShift({ requestId, employeeId: employeeId.trim(), startsAt: s, endsAt: e, area: area.trim(), reasonCode })
          : null;
      }}
    >
      <TextField label={t("hr.employee.id")} value={employeeId} onChange={(e) => setEmployeeId(e.target.value)} required autoComplete="off" />
      <TextField label={t("common.from")} type="datetime-local" value={startsAt} onChange={(e) => setStartsAt(e.target.value)} required />
      <TextField label={t("common.to")} type="datetime-local" value={endsAt} onChange={(e) => setEndsAt(e.target.value)} required />
      <TextField label={t("hr.shift.area")} value={area} onChange={(e) => setArea(e.target.value)} required />
    </OperationForm>
  );
}

function ShiftsContent() {
  const { t, locale } = useI18n();
  const [from, setFrom] = useState(todayLocal());
  const [to, setTo] = useState(todayLocal());
  const [employeeId, setEmployeeId] = useState("");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const shifts = useShifts(from, to, employeeId.trim(), token);
  const attendance = useAttendance(from, to, employeeId.trim(), token);
  const reload = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("screen.hr.shifts")}
      actions={
        <Can screen={SCREEN_SHIFTS} action="plan">
          <Button size="small" icon="add" onClick={() => setOpen(true)}>{t("hr.shift.plan")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={shifts.error ?? attendance.error} />
      <Section flush>
        <div className="grid-filter">
          <TextField label={t("common.from")} type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
          <TextField label={t("common.to")} type="date" value={to} onChange={(e) => setTo(e.target.value)} />
          <TextField label={t("hr.employee.id")} value={employeeId} onChange={(e) => setEmployeeId(e.target.value)} autoComplete="off" />
        </div>
        <DataGrid<ShiftView>
          label={t("screen.hr.shifts")}
          rows={shifts.items}
          loading={shifts.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "emp", header: t("hr.employee.id"), cell: (x) => x.employeeId.slice(0, 8) },
            { key: "start", header: t("hr.shift.start"), cell: (x) => formatDateTime(locale, x.startsAt) },
            { key: "end", header: t("hr.shift.end"), cell: (x) => formatDateTime(locale, x.endsAt) },
            { key: "area", header: t("hr.shift.area"), cell: (x) => x.area },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) =>
                x.status === "Planned" ? (
                  <ActionButton label={t("hr.shift.cancel")} variant="danger" call={(rc) => (api) => createHrService(api).cancelShift(x.id, rc)} onDone={reload} />
                ) : null,
            },
          ]}
        />
        <LoadMore show={shifts.hasMore} pending={shifts.loadingMore} onClick={() => void shifts.loadMore()} />
      </Section>
      <Section flush title={t("screen.hr.attendance")}>
        <DataGrid<AttendanceView>
          label={t("screen.hr.attendance")}
          rows={attendance.items}
          loading={attendance.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "emp", header: t("hr.employee.id"), cell: (x) => x.employeeId.slice(0, 8) },
            { key: "at", header: t("common.time"), cell: (x) => formatDateTime(locale, x.at) },
            { key: "dir", header: t("hr.attendance.direction"), cell: (x) => label(t, `hr.attendance.dir.${x.direction}`) },
            { key: "src", header: t("hr.attendance.source"), cell: (x) => label(t, `hr.attendance.src.${x.source}`) },
          ]}
        />
        <LoadMore show={attendance.hasMore} pending={attendance.loadingMore} onClick={() => void attendance.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("hr.shift.plan")} onClose={() => setOpen(false)}>
        <PlanShiftForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function ShiftsPage() {
  return (
    <ScreenGuard screen={SCREEN_SHIFTS}>
      <ShiftsContent />
    </ScreenGuard>
  );
}
