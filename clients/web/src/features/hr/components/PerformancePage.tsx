"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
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
import { createHrService } from "../api/hrService";
import type { DisciplineView, PerformanceView } from "../api/hrService";
import { SCREEN_DISCIPLINE, SCREEN_PERFORMANCE } from "./screens";
import { todayLocal } from "@/shared/format/format";
import { EmployeePicker } from "./EmployeePicker";
import { useEmployeeNames } from "../hooks/useHr";

export const DISCIPLINE_KINDS = ["Verbal", "Written", "Final", "Suspension"] as const;

function PerformanceForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [employeeId, setEmployeeId] = useState("");
  const [periodStart, setPeriodStart] = useState(todayLocal());
  const [periodEnd, setPeriodEnd] = useState(todayLocal());
  const [score, setScore] = useState("");
  const [comment, setComment] = useState("");
  const requestId = useRequestId(JSON.stringify([employeeId, periodStart, periodEnd, score, comment]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = Number(score);
        return employeeId.trim() && Number.isInteger(value) && value >= 1 && value <= 5 && periodStart <= periodEnd
          ? (api) => createHrService(api).recordPerformance({ requestId, employeeId: employeeId.trim(), periodStart, periodEnd, score: value, comment: comment.trim() || null, reasonCode })
          : null;
      }}
    >
      <EmployeePicker value={employeeId} onChange={setEmployeeId} required />
      <TextField label={t("common.from")} type="date" value={periodStart} onChange={(e) => setPeriodStart(e.target.value)} required />
      <TextField label={t("common.to")} type="date" value={periodEnd} onChange={(e) => setPeriodEnd(e.target.value)} required />
      <TextField label={t("hr.performance.score")} inputMode="numeric" value={score} onChange={(e) => setScore(e.target.value)} required />
      <TextField label={t("common.note")} value={comment} onChange={(e) => setComment(e.target.value)} />
    </OperationForm>
  );
}

function DisciplineForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [employeeId, setEmployeeId] = useState("");
  const [kind, setKind] = useState<string>(DISCIPLINE_KINDS[0]);
  const [date, setDate] = useState(todayLocal());
  const [description, setDescription] = useState("");
  const requestId = useRequestId(JSON.stringify([employeeId, kind, date, description]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        employeeId.trim() && description.trim()
          ? (api) => createHrService(api).recordDiscipline({ requestId, employeeId: employeeId.trim(), kind, date, description: description.trim(), reasonCode })
          : null
      }
    >
      <EmployeePicker value={employeeId} onChange={setEmployeeId} required />
      <SelectField label={t("hr.discipline.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {DISCIPLINE_KINDS.map((k) => (
          <option key={k} value={k}>{label(t, `hr.discipline.kind.${k}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("common.date")} type="date" value={date} onChange={(e) => setDate(e.target.value)} required />
      <TextField label={t("common.note")} value={description} onChange={(e) => setDescription(e.target.value)} required />
    </OperationForm>
  );
}

function PerformanceContent() {
  const { t, locale } = useI18n();
  const nameOf = useEmployeeNames();
  const [token, setToken] = useState(0);
  const [dialog, setDialog] = useState<"performance" | "discipline" | null>(null);
  const perf = useCursorList<PerformanceView>(`hr/performance#${token}`, (api, cursor) => createHrService(api).performance("", cursor));
  const discipline = useCursorList<DisciplineView>(`hr/discipline#${token}`, (api, cursor) => createHrService(api).discipline("", cursor));
  const reload = () => setToken((n) => n + 1);
  return (
    <Page title={t("screen.hr.performance")}>
      <ProblemAlert error={perf.error ?? discipline.error} />
      <Section flush title={t("hr.performance.title")} aside={<Can screen={SCREEN_PERFORMANCE} action="record"><Button size="small" icon="add" onClick={() => setDialog("performance")}>{t("common.add")}</Button></Can>}>
        <DataGrid<PerformanceView>
          label={t("hr.performance.title")}
          rows={perf.items}
          loading={perf.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "emp", header: t("hr.employee.pick"), cell: (x) => nameOf(x.employeeId) },
            { key: "period", header: t("hr.period.title"), cell: (x) => `${formatDate(locale, x.periodStart)} – ${formatDate(locale, x.periodEnd)}` },
            { key: "score", header: t("hr.performance.score"), align: "end", cell: (x) => x.score },
            { key: "comment", header: t("common.note"), className: "wrap", cell: (x) => x.comment },
          ]}
        />
        <LoadMore show={perf.hasMore} pending={perf.loadingMore} onClick={() => void perf.loadMore()} />
      </Section>
      <Section flush title={t("hr.discipline.title")} aside={<Can screen={SCREEN_DISCIPLINE} action="record"><Button size="small" icon="add" onClick={() => setDialog("discipline")}>{t("common.add")}</Button></Can>}>
        <DataGrid<DisciplineView>
          label={t("hr.discipline.title")}
          rows={discipline.items}
          loading={discipline.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "emp", header: t("hr.employee.pick"), cell: (x) => nameOf(x.employeeId) },
            { key: "kind", header: t("hr.discipline.kind"), cell: (x) => label(t, `hr.discipline.kind.${x.kind}`) },
            { key: "date", header: t("common.date"), cell: (x) => formatDate(locale, x.date) },
            { key: "desc", header: t("common.note"), className: "wrap", cell: (x) => x.description },
          ]}
        />
        <LoadMore show={discipline.hasMore} pending={discipline.loadingMore} onClick={() => void discipline.loadMore()} />
      </Section>
      <OperationDialog open={dialog === "performance"} title={t("hr.performance.title")} onClose={() => setDialog(null)}>
        <PerformanceForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); reload(); }} />
      </OperationDialog>
      <OperationDialog open={dialog === "discipline"} title={t("hr.discipline.title")} onClose={() => setDialog(null)}>
        <DisciplineForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function PerformancePage() {
  return (
    <ScreenGuard screen={SCREEN_PERFORMANCE}>
      <PerformanceContent />
    </ScreenGuard>
  );
}
