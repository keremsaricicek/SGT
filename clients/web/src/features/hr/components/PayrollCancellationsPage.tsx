"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { newRequestId } from "@/shared/format/decimal";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHrGapService, CANCELLATION_KINDS } from "../api/hrGapService";
import type { CancellationView } from "../api/hrGapService";
import { createHrService } from "../api/hrService";
import type { AdvanceView, DeductionView } from "../api/hrService";
import { useEmployeeNames } from "../hooks/useHr";
import { HR_STATUSES } from "./LeavesPage";
import { SCREEN_PAYROLL_CANCELLATIONS } from "./screens";

type Item = { id: string; kind: string; employeeId: string; amount: string; currency: string };

function RequestForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const nameOf = useEmployeeNames();
  const [kind, setKind] = useState<string>(CANCELLATION_KINDS[0]);
  const [itemId, setItemId] = useState("");
  const [requestId] = useState(() => newRequestId());
  const items = useApiQuery(`hr/cancel-items/${kind}`, (api) => {
    const hr = createHrService(api);
    const load = kind === "Advance" ? hr.advances("Approved", null) : hr.deductions("Approved", null);
    return load.then((page) =>
      page.items.map((x: AdvanceView | DeductionView): Item => ({ id: x.id, kind, employeeId: x.employeeId, amount: String(x.amount), currency: x.currency })),
    );
  });
  return (
    <OperationForm
      submitLabel={t("hr.gap.cancel.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (itemId ? (api) => createHrGapService(api).requestCancellation(requestId, kind, itemId, reasonCode) : null)}
    >
      <p className="info-note span-all">{t("hr.gap.cancel.hint")}</p>
      <SelectField label={t("hr.gap.cancel.kind")} value={kind} onChange={(e) => { setKind(e.target.value); setItemId(""); }} required>
        {CANCELLATION_KINDS.map((k) => (
          <option key={k} value={k}>{t(`hr.gap.cancel.kind.${k}`)}</option>
        ))}
      </SelectField>
      <SelectField label={t("hr.gap.cancel.item")} value={itemId} onChange={(e) => setItemId(e.target.value)} required>
        <option value="">{t("pick.choose")}</option>
        {(items.data ?? []).map((x) => (
          <option key={x.id} value={x.id}>
            {nameOf(x.employeeId)} · {x.currency} {x.amount}
          </option>
        ))}
      </SelectField>
    </OperationForm>
  );
}

function CancellationsContent() {
  const { t } = useI18n();
  const nameOf = useEmployeeNames();
  const [status, setStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useCursorList<CancellationView>(`hr/payroll/cancellations?${status}#${token}`, (api, cursor) => createHrGapService(api).cancellations(status, cursor));
  const reload = () => setToken((n) => n + 1);
  return (
    <Page title={t("hr.gap.cancel.title")} actions={<Can screen={SCREEN_PAYROLL_CANCELLATIONS} action="request"><Button icon="add" onClick={() => setOpen(true)}>{t("hr.gap.cancel.request")}</Button></Can>}>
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
        <DataGrid<CancellationView>
          label={t("hr.gap.cancel.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(c) => c.id}
          columns={[
            { key: "kind", header: t("hr.gap.cancel.kind"), cell: (c) => (c.kind === "Advance" ? t("hr.gap.cancel.kind.Advance") : t("hr.gap.cancel.kind.Deduction")) },
            { key: "emp", header: t("hr.employee.pick"), cell: (c) => nameOf(c.employeeId) },
            { key: "remaining", header: t("common.amount"), align: "end", cell: (c) => <><span className="muted">{c.currency}</span> <Amount value={c.remaining} /></> },
            { key: "status", header: t("common.status"), cell: (c) => <StatusBadge status={c.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (c) =>
                c.status === "Pending" ? (
                  <Can screen={SCREEN_PAYROLL_CANCELLATIONS} action="approve">
                    <span className="row-actions">
                      <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createHrGapService(api).decideCancellation(c.id, true, rc)} onDone={reload} />
                      <ActionButton label={t("common.reject")} call={(rc) => (api) => createHrGapService(api).decideCancellation(c.id, false, rc)} onDone={reload} />
                    </span>
                  </Can>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("hr.gap.cancel.request")} onClose={() => setOpen(false)}>
        <RequestForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function PayrollCancellationsPage() {
  return (
    <ScreenGuard screen={SCREEN_PAYROLL_CANCELLATIONS}>
      <CancellationsContent />
    </ScreenGuard>
  );
}
