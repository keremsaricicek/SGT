"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n, useT } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { AmountField, CurrencyField } from "@/shared/ui/MoneyFields";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createTableService, parseNonNegative } from "../api/tableService";
import type { DropSession, TableOperation } from "../api/tableService";
import { useDrops, useDropSessions, useTables } from "../hooks/useTables";
import { SCREEN_DROP } from "./screens";
import { TableOperationsGrid } from "./TableOperationsGrid";
import { TableSelect } from "./TableSelect";

type Dialog =
  | { kind: "openSession" }
  | { kind: "closeSession"; session: DropSession }
  | { kind: "count"; session: DropSession }
  | { kind: "correction"; entry: TableOperation }
  | null;

function OpenSessionForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const requestId = useRequestId("open-session");
  return (
    <OperationForm submitLabel={t("tbl.openSession")} onCancel={onCancel} onDone={onDone} build={(reasonCode) => (api) => createTableService(api).openDropSession(requestId, reasonCode)}>
      <p className="span-all">{t("tbl.openSessionHint")}</p>
    </OperationForm>
  );
}

function CloseSessionForm({ session, onCancel, onDone }: { session: DropSession; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  return (
    <OperationForm submitLabel={t("tbl.closeSession")} onCancel={onCancel} onDone={onDone} build={(reasonCode) => (api) => createTableService(api).closeDropSession(session.id, reasonCode)}>
      <p className="span-all">{t("tbl.closeSessionHint", { date: session.businessDate })}</p>
    </OperationForm>
  );
}

function CountForm({ session, onCancel, onDone }: { session: DropSession; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const tables = useTables(0);
  const [code, setCode] = useState("");
  const [currency, setCurrency] = useState("TRY");
  const [counted, setCounted] = useState("");
  const [expected, setExpected] = useState("");
  const [note, setNote] = useState("");
  const requestId = useRequestId(JSON.stringify([session.id, code, currency, counted, expected, note]));
  return (
    <OperationForm
      submitLabel={t("vault.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const c = parseNonNegative(counted);
        const e = parseNonNegative(expected);
        if (!code || c === null || e === null || !note.trim()) return null;
        return (api) =>
          createTableService(api).requestDrop({
            requestId,
            sessionId: session.id,
            tableCode: code,
            counted: [{ instrument: "Cash", currency, amount: c }],
            expected: [{ instrument: "Cash", currency, amount: e }],
            note: note.trim(),
            reasonCode,
          });
      }}
    >
      <TableSelect tables={tables.data} value={code} onChange={(v) => { setCode(v); const x = tables.data?.find((r) => r.code === v); if (x) setCurrency(x.currency); }} />
      <CurrencyField value={currency} onChange={setCurrency} />
      <AmountField label={t("tbl.counted")} value={counted} onChange={setCounted} />
      <AmountField label={t("tbl.expected")} value={expected} onChange={setExpected} />
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} required className="span-all" />
      <p className="muted span-all">{t("tbl.noPersonalData")}</p>
    </OperationForm>
  );
}

function CorrectionForm({ entry, onCancel, onDone }: { entry: TableOperation; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const [note, setNote] = useState("");
  const requestId = useRequestId(JSON.stringify([entry.id, note]));
  return (
    <OperationForm
      submitLabel={t("tbl.correct")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (note.trim() ? (api) => createTableService(api).requestCorrection(entry.id, { requestId, note: note.trim(), reasonCode }) : null)}
    >
      <p className="span-all">{t("tbl.correctHint", { code: entry.tableCode ?? "" })}</p>
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} required className="span-all" />
    </OperationForm>
  );
}

function DropContent() {
  const { t, locale } = useI18n();
  const [token, setToken] = useState(0);
  const sessions = useDropSessions(token);
  const [selected, setSelected] = useState<string | null>(null);
  const current = selected ?? sessions.items?.[0]?.id ?? null;
  const entries = useDrops(current, "", token);
  const [dialog, setDialog] = useState<Dialog>(null);
  const refresh = () => setToken((n) => n + 1);
  const done = () => {
    setDialog(null);
    refresh();
  };
  const session = sessions.items?.find((s) => s.id === current);
  const hasOpen = sessions.items?.some((s) => s.status === "Open") ?? false;
  return (
    <Page
      title={t("tbl.dropTitle")}
      actions={
        <>
          <Can screen={SCREEN_DROP} action="session">
            {!hasOpen ? <Button icon="add" onClick={() => setDialog({ kind: "openSession" })}>{t("tbl.openSession")}</Button> : null}
          </Can>
          <Button icon="refresh" onClick={refresh}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={sessions.error} />
      <Section title={t("tbl.sessions")} flush>
        <DataGrid<DropSession>
          label={t("tbl.sessions")}
          rows={sessions.items}
          loading={sessions.loading}
          rowKey={(s) => s.id}
          columns={[
            { key: "date", header: t("common.date"), cell: (s) => <strong>{s.businessDate}</strong> },
            { key: "status", header: t("common.status"), cell: (s) => <Badge tone={s.status === "Open" ? "info" : "neutral"}>{t(`tbl.session.${s.status}` as "tbl.session.Open")}</Badge> },
            { key: "opened", header: t("tbl.openedAt"), cell: (s) => formatDateTime(locale, s.openedAt) },
            { key: "entries", header: t("tbl.entries"), align: "end", cell: (s) => `${s.entries}${s.pendingEntries ? ` (+${s.pendingEntries} ${t("status.Pending").toLowerCase()})` : ""}` },
            {
              key: "totals",
              header: t("tbl.totals"),
              cell: (s) =>
                s.totals.map((x) => (
                  <div key={x.currency} className="tabular">
                    {x.currency} <Amount value={x.counted} /> / <Amount value={x.expected} /> <Amount value={x.variance} signed />
                    {x.flagged ? <Badge tone="danger">{t("tbl.flagged")}</Badge> : null}
                  </div>
                )),
            },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (s) => (
                <>
                  <Button size="small" onClick={() => setSelected(s.id)}>{t("common.details")}</Button>
                  {s.status === "Open" ? (
                    <>
                      <Can screen={SCREEN_DROP} action="enter">
                        <Button size="small" onClick={() => setDialog({ kind: "count", session: s })}>{t("tbl.addCount")}</Button>
                      </Can>
                      <Can screen={SCREEN_DROP} action="session">
                        <Button size="small" onClick={() => setDialog({ kind: "closeSession", session: s })}>{t("tbl.closeSession")}</Button>
                      </Can>
                    </>
                  ) : null}
                </>
              ),
            },
          ]}
        />
        <LoadMore show={sessions.hasMore} pending={sessions.loadingMore} onClick={() => void sessions.loadMore()} />
      </Section>
      {session ? (
        <Section title={`${t("tbl.entriesOf")} ${session.businessDate}`} flush>
          <TableOperationsGrid
            title={t("tbl.entries")}
            rows={entries.items}
            loading={entries.loading}
            error={entries.error}
            hasMore={entries.hasMore}
            loadingMore={entries.loadingMore}
            onLoadMore={() => void entries.loadMore()}
            decisionScreen={SCREEN_DROP}
            decide={(id, approve, reasonCode) => (api) => createTableService(api).decideDrop(id, approve, reasonCode)}
            onChanged={refresh}
            showDropColumns
            rowAction={(op) =>
              op.kind === "TableDrop" && op.status === "Approved" ? (
                <Can screen={SCREEN_DROP} action="correct">
                  <Button size="small" onClick={() => setDialog({ kind: "correction", entry: op })}>{t("tbl.correct")}</Button>
                </Can>
              ) : null
            }
          />
        </Section>
      ) : null}
      <OperationDialog
        open={dialog !== null}
        title={dialog?.kind === "openSession" ? t("tbl.openSession") : dialog?.kind === "closeSession" ? t("tbl.closeSession") : dialog?.kind === "count" ? t("tbl.addCount") : t("tbl.correct")}
        onClose={() => setDialog(null)}
      >
        {dialog?.kind === "openSession" ? <OpenSessionForm onCancel={() => setDialog(null)} onDone={done} /> : null}
        {dialog?.kind === "closeSession" ? <CloseSessionForm session={dialog.session} onCancel={() => setDialog(null)} onDone={done} /> : null}
        {dialog?.kind === "count" ? <CountForm session={dialog.session} onCancel={() => setDialog(null)} onDone={done} /> : null}
        {dialog?.kind === "correction" ? <CorrectionForm entry={dialog.entry} onCancel={() => setDialog(null)} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function DropCountPage() {
  return (
    <ScreenGuard screen={SCREEN_DROP}>
      <DropContent />
    </ScreenGuard>
  );
}

