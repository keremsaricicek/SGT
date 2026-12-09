"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDate, formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createAccountingService } from "../api/accountingService";
import type { Reversal } from "../api/types";
import { DECISION_STATUSES } from "../api/types";
import { useReversals } from "../hooks/useAccounting";
import { SCREEN_REVERSAL } from "./screens";

function ReversalsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<Reversal | null>(null);
  const list = useReversals(status, token);
  const close = () => setActive(null);
  return (
    <Page
      title={t("acc.reversal.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={<Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {DECISION_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<Reversal>
          label={t("acc.reversal.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(r) => r.id}
          columns={[
            { key: "journal", header: t("acc.reversal.journal"), cell: (r) => <code>{r.journalId.slice(0, 8)}</code> },
            { key: "date", header: t("acc.journal.reversalDate"), cell: (r) => formatDate(locale, r.entryDate) },
            { key: "status", header: t("common.status"), cell: (r) => <StatusBadge status={r.status} /> },
            { key: "requestedAt", header: t("common.requestedAt"), cell: (r) => formatDateTime(locale, r.requestedAt) },
            { key: "requestedBy", header: t("common.requestedBy"), cell: (r) => <code>{r.requestedBy.slice(0, 8)}</code> },
            { key: "decidedAt", header: t("common.decidedAt"), cell: (r) => formatDateTime(locale, r.decidedAt) },
            { key: "reversal", header: t("acc.reversal.result"), cell: (r) => (r.reversalJournalId ? <code>{r.reversalJournalId.slice(0, 8)}</code> : "—") },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (r) => (r.status === "Pending" && policy.can(SCREEN_REVERSAL, "approve") ? <Button size="small" onClick={() => setActive(r)}>{t("common.decide")}</Button> : null),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={t("common.decision")} onClose={close}>
        {active ? (
          <DecisionForm
            onCancel={close}
            onDone={() => {
              close();
              setToken((n) => n + 1);
            }}
            decide={(approve, reasonCode) => (api) => createAccountingService(api).decideReversal(active.id, approve, reasonCode)}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function ReversalsPage() {
  return (
    <ScreenGuard screen={SCREEN_REVERSAL}>
      <ReversalsContent />
    </ScreenGuard>
  );
}
