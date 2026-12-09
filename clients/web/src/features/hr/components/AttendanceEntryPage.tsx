"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime, localInputToIso, todayLocal } from "@/shared/format/format";
import { newRequestId } from "@/shared/format/decimal";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { label } from "@/shared/i18n/dynamicLabel";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createHrGapService } from "../api/hrGapService";
import { createHrService } from "../api/hrService";
import type { AttendanceView } from "../api/hrService";
import { useEmployeeNames } from "../hooks/useHr";
import { EmployeePicker } from "./EmployeePicker";
import { SCREEN_ATTENDANCE } from "./screens";

const DIRECTIONS = ["In", "Out"] as const;

function ClockForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [cardNumber, setCardNumber] = useState("");
  const [direction, setDirection] = useState("");
  const [requestId] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("hr.gap.att.clock")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (cardNumber.trim() ? (api) => createHrGapService(api).clockByCard(requestId, cardNumber.trim(), direction || null, reasonCode) : null)}
    >
      <p className="info-note span-all">{t("hr.gap.att.clockHint")}</p>
      <TextField label={t("hr.gap.att.card")} value={cardNumber} onChange={(e) => setCardNumber(e.target.value)} autoComplete="off" required />
      <SelectField label={t("hr.gap.att.direction")} value={direction} onChange={(e) => setDirection(e.target.value)}>
        <option value="">{t("hr.gap.att.auto")}</option>
        {DIRECTIONS.map((d) => (
          <option key={d} value={d}>{label(t, `hr.attendance.dir.${d}`)}</option>
        ))}
      </SelectField>
    </OperationForm>
  );
}

function CorrectForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [employeeId, setEmployeeId] = useState("");
  const [direction, setDirection] = useState<string>(DIRECTIONS[0]);
  const [at, setAt] = useState("");
  const [requestId] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("hr.gap.att.correct")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const iso = localInputToIso(at);
        return employeeId && iso ? (api) => createHrGapService(api).correctAttendance(requestId, employeeId, direction, iso, reasonCode) : null;
      }}
    >
      <p className="info-note span-all">{t("hr.gap.att.correctHint")}</p>
      <EmployeePicker value={employeeId} onChange={setEmployeeId} required />
      <SelectField label={t("hr.gap.att.direction")} value={direction} onChange={(e) => setDirection(e.target.value)} required>
        {DIRECTIONS.map((d) => (
          <option key={d} value={d}>{label(t, `hr.attendance.dir.${d}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("common.time")} type="datetime-local" value={at} onChange={(e) => setAt(e.target.value)} required />
    </OperationForm>
  );
}

function AttendanceContent() {
  const { t, locale } = useI18n();
  const nameOf = useEmployeeNames();
  const [day, setDay] = useState(todayLocal());
  const [employeeId, setEmployeeId] = useState("");
  const [token, setToken] = useState(0);
  const [dialog, setDialog] = useState<"clock" | "correct" | null>(null);
  const from = localInputToIso(`${day}T00:00`) ?? "";
  const to = localInputToIso(`${day}T23:59`) ?? "";
  const list = useCursorList<AttendanceView>(`hr/attendance/entry?${day}&${employeeId}#${token}`, (api, cursor) =>
    createHrService(api).attendance(from, to, employeeId, cursor),
  );
  const reload = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("hr.gap.att.title")}
      actions={
        <Can screen={SCREEN_ATTENDANCE} action="clock">
          <Button icon="add" onClick={() => setDialog("clock")}>{t("hr.gap.att.clock")}</Button>
          <Button onClick={() => setDialog("correct")}>{t("hr.gap.att.correct")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <TextField label={t("common.date")} type="date" value={day} onChange={(e) => setDay(e.target.value)} />
          <EmployeePicker value={employeeId} onChange={setEmployeeId} allowAll />
        </div>
        <DataGrid<AttendanceView>
          label={t("hr.gap.att.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "emp", header: t("hr.employee.pick"), cell: (x) => nameOf(x.employeeId) },
            { key: "at", header: t("common.time"), cell: (x) => formatDateTime(locale, x.at) },
            { key: "dir", header: t("hr.attendance.direction"), cell: (x) => label(t, `hr.attendance.dir.${x.direction}`) },
            { key: "src", header: t("hr.attendance.source"), cell: (x) => label(t, `hr.attendance.src.${x.source}`) },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={dialog === "clock"} title={t("hr.gap.att.clock")} onClose={() => setDialog(null)}>
        <ClockForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); reload(); }} />
      </OperationDialog>
      <OperationDialog open={dialog === "correct"} title={t("hr.gap.att.correct")} onClose={() => setDialog(null)}>
        <CorrectForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function AttendanceEntryPage() {
  return (
    <ScreenGuard screen={SCREEN_ATTENDANCE}>
      <AttendanceContent />
    </ScreenGuard>
  );
}
