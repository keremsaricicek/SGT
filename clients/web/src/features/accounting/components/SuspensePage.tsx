"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createAccountingService } from "../api/accountingService";
import type { ReprocessSummary, SuspenseItem } from "../api/types";
import { SUSPENSE_STATUSES } from "../api/types";
import { useSuspense } from "../hooks/useAccounting";
import { SCREEN_SUSPENSE } from "./screens";

/** Yeniden işleme: sunucu bir turda sınırlı sayıda kayıt dener; imleç dönerse devam eden tur için aynı pencerede tekrar çalıştırılır. */
function ReprocessForm({ onCancel }: { onCancel: () => void }) {
  const { t } = useI18n();
  const [entryDate, setEntryDate] = useState("");
  const [cursor, setCursor] = useState<string | null>(null);
  const [summary, setSummary] = useState<ReprocessSummary | null>(null);
  return (
    <>
      <OperationForm
        submitLabel={cursor ? t("acc.suspense.continue") : t("acc.suspense.reprocess")}
        onCancel={onCancel}
        onDone={(result) => {
          const next = result as ReprocessSummary;
          setSummary(next);
          setCursor(next.nextCursor ?? null);
        }}
        build={(reasonCode) => (api) => createAccountingService(api).reprocess(entryDate || null, cursor, reasonCode)}
      >
        <p className="info-note span-all">{t("acc.suspense.hint")}</p>
        <TextField label={t("acc.suspense.entryDate")} type="date" value={entryDate} onChange={(e) => setEntryDate(e.target.value)} disabled={cursor !== null} />
      </OperationForm>
      {summary ? (
        <p role="status">
          {t("acc.suspense.summary", { attempted: summary.attempted, resolved: summary.resolved, open: summary.stillOpen })}
        </p>
      ) : null}
    </>
  );
}

function SuspenseContent() {
  const { t, locale } = useI18n();
  const [status, setStatus] = useState("Open");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useSuspense(status, token);
  const refresh = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("acc.suspense.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_SUSPENSE} action="reprocess">
            <Button icon="reprocess" onClick={() => setOpen(true)}>{t("acc.suspense.reprocess")}</Button>
          </Can>
          <Button icon="refresh" onClick={refresh}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {SUSPENSE_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`acc.suspense.status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<SuspenseItem>
          label={t("acc.suspense.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(s) => s.id}
          columns={[
            { key: "occurred", header: t("common.time"), cell: (s) => formatDateTime(locale, s.occurredAt) },
            { key: "sourceKey", header: t("acc.mapping.sourceKey"), cell: (s) => <code>{s.sourceKey}</code> },
            { key: "description", header: t("common.description"), className: "wrap", cell: (s) => s.description },
            { key: "amount", header: t("common.amount"), align: "end", cell: (s) => <><span className="muted">{s.currency}</span> <Amount value={s.amount} /></> },
            { key: "reason", header: t("acc.suspense.reason"), className: "wrap", cell: (s) => s.reason },
            { key: "status", header: t("common.status"), cell: (s) => <Badge tone={s.status === "Resolved" ? "success" : "warning"}>{t(`acc.suspense.status.${s.status as "Open"}`)}</Badge> },
            { key: "journal", header: t("acc.suspense.journal"), cell: (s) => (s.journalId ? <code>{s.journalId.slice(0, 8)}</code> : "—") },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("acc.suspense.reprocess")} onClose={() => { setOpen(false); refresh(); }}>
        <ReprocessForm onCancel={() => { setOpen(false); refresh(); }} />
      </OperationDialog>
    </Page>
  );
}

export function SuspensePage() {
  return (
    <ScreenGuard screen={SCREEN_SUSPENSE}>
      <SuspenseContent />
    </ScreenGuard>
  );
}
