"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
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
import { StatusBadge } from "@/shared/ui/status";
import { BACKGROUND_KINDS, BACKGROUND_RESULTS, createHrGapService } from "../api/hrGapService";
import type { BackgroundCheckView } from "../api/hrGapService";
import { EmployeePicker } from "./EmployeePicker";
import { useEmployeeNames } from "../hooks/useHr";
import { SCREEN_BACKGROUND_CHECKS } from "./screens";

function RecordForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [employeeId, setEmployeeId] = useState("");
  const [kind, setKind] = useState<string>(BACKGROUND_KINDS[0]);
  const [result, setResult] = useState<string>("Pending");
  const [validUntil, setValidUntil] = useState("");
  const [requestId] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("hr.gap.bg.record")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        employeeId
          ? (api) =>
              createHrGapService(api).recordBackgroundCheck({
                requestId,
                employeeId,
                candidateId: null,
                kind,
                result,
                validUntil: validUntil || null,
                reasonCode,
              })
          : null
      }
    >
      <EmployeePicker value={employeeId} onChange={setEmployeeId} required />
      <SelectField label={t("hr.gap.bg.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {BACKGROUND_KINDS.map((k) => (
          <option key={k} value={k}>{t(`hr.gap.bg.kind.${k}`)}</option>
        ))}
      </SelectField>
      <SelectField label={t("hr.gap.bg.result")} value={result} onChange={(e) => setResult(e.target.value)} required>
        {BACKGROUND_RESULTS.map((r) => (
          <option key={r} value={r}>{t(`hr.gap.bg.result.${r}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("hr.gap.bg.validUntil")} type="date" value={validUntil} onChange={(e) => setValidUntil(e.target.value)} />
    </OperationForm>
  );
}

function BackgroundContent() {
  const { t, locale } = useI18n();
  const nameOf = useEmployeeNames();
  const [employeeId, setEmployeeId] = useState("");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useCursorList<BackgroundCheckView>(`hr/background-checks?${employeeId}#${token}`, (api, cursor) => createHrGapService(api).backgroundChecks(employeeId, cursor));
  const reload = () => setToken((n) => n + 1);
  return (
    <Page title={t("hr.gap.bg.title")} actions={<Can screen={SCREEN_BACKGROUND_CHECKS} action="record"><Button icon="add" onClick={() => setOpen(true)}>{t("hr.gap.bg.record")}</Button></Can>}>
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <EmployeePicker value={employeeId} onChange={setEmployeeId} allowAll />
        </div>
        <DataGrid<BackgroundCheckView>
          label={t("hr.gap.bg.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(c) => c.id}
          columns={[
            { key: "emp", header: t("hr.employee.pick"), cell: (c) => (c.employeeId ? nameOf(c.employeeId) : "—") },
            { key: "kind", header: t("hr.gap.bg.kind"), cell: (c) => label(t, `hr.gap.bg.kind.${c.kind}`) },
            { key: "result", header: t("hr.gap.bg.result"), cell: (c) => <StatusBadge status={c.result} /> },
            { key: "valid", header: t("hr.gap.bg.validUntil"), cell: (c) => formatDate(locale, c.validUntil) },
            { key: "at", header: t("hr.gap.bg.recordedAt"), cell: (c) => formatDate(locale, c.recordedAt) },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("hr.gap.bg.record")} onClose={() => setOpen(false)}>
        <RecordForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function BackgroundChecksPage() {
  return (
    <ScreenGuard screen={SCREEN_BACKGROUND_CHECKS}>
      <BackgroundContent />
    </ScreenGuard>
  );
}
