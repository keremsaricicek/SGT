"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { newRequestId, parsePositiveAmount } from "@/shared/format/decimal";
import { formatAmount, formatDateTime, todayLocal } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { AmountField, CurrencyField } from "@/shared/ui/MoneyFields";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { PanelRow, TargetProposal } from "../api/reportsService";
import { TARGET_KINDS, TARGET_PERIODS, TARGET_STATUSES, barPercent, createReportsService, freshness } from "../api/reportsService";
import { useManagementPanel, useTargetProposals } from "../hooks/useReports";

const SCREEN = "report.targets";

function ProposeForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [period, setPeriod] = useState<string>("Daily");
  const [kind, setKind] = useState<string>("WinTarget");
  const [currency, setCurrency] = useState("TRY");
  const [amount, setAmount] = useState("");
  const [note, setNote] = useState("");
  const [requestId] = useState(newRequestId);
  return (
    <OperationForm
      submitLabel={t("targets.propose")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        if (!value) return null;
        return (api) => createReportsService(api).proposeTarget({ requestId, period, kind, currency, amount: value, note: note.trim() || null, reasonCode });
      }}
    >
      <SelectField label={t("targets.period")} value={period} onChange={(e) => setPeriod(e.target.value)}>
        {TARGET_PERIODS.map((p) => <option key={p} value={p}>{t(`targets.period.${p}`)}</option>)}
      </SelectField>
      <SelectField label={t("common.kind")} value={kind} onChange={(e) => setKind(e.target.value)}>
        {TARGET_KINDS.map((k) => <option key={k} value={k}>{t(`targets.kind.${k}`)}</option>)}
      </SelectField>
      <CurrencyField value={currency} onChange={setCurrency} />
      <AmountField label={t("common.amount")} value={amount} onChange={setAmount} />
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} className="span-all" maxLength={200} autoComplete="off" />
    </OperationForm>
  );
}

function ProgressRow({ row }: { row: PanelRow }) {
  const { locale } = useI18n();
  const width = barPercent(row.percent);
  const bad = row.status === "Exceeded";
  return (
    <div className="target-bar" role="img" aria-label={`${formatAmount(locale, row.percent)} %`}>
      <span className={bad ? "bar-fill bad" : "bar-fill"} style={{ width: `${width}%` }} />
      <em className="tabular">{formatAmount(locale, row.percent)} %</em>
    </div>
  );
}

const STATUS_TONE: Record<string, "success" | "warning" | "danger" | "neutral"> = {
  Reached: "success",
  WithinBudget: "success",
  Behind: "warning",
  Exceeded: "danger",
};

function ManagementContent() {
  const { t, locale } = useI18n();
  const [date, setDate] = useState(todayLocal);
  const [token, setToken] = useState(0);
  const [status, setStatus] = useState("");
  const [dialog, setDialog] = useState<"propose" | TargetProposal | null>(null);
  const panel = useManagementPanel(date, token);
  const list = useTargetProposals(status, token);
  const view = panel.data;
  const stale = freshness(view, panel.error !== undefined) === "stale";
  const close = () => setDialog(null);
  const refresh = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("panel.title")}
      meta={view ? <>{t("liveFloor.updatedAt")}: {formatDateTime(locale, view.updatedAt)}</> : null}
      actions={
        <>
          <TextField label={t("common.date")} type="date" value={date} max={todayLocal()} onChange={(e) => setDate(e.target.value)} />
          <Can screen={SCREEN} action="propose">
            <Button icon="add" onClick={() => setDialog("propose")}>{t("targets.propose")}</Button>
          </Can>
          <Button icon="refresh" onClick={refresh}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={panel.error ?? list.error} />
      {stale ? <p className="info-note warn" role="alert">{t("panel.stale")}</p> : null}
      {view && view.alerts.length > 0 ? (
        <Section title={t("panel.alerts")} aside={view.alerts.length}>
          <ul className="alert-list">
            {view.alerts.map((a) => (
              <li key={`${a.alertKind}-${a.period}-${a.currency}`}>
                <Badge tone={a.alertKind === "WinTargetReached" ? "success" : "danger"}>{t(`panel.alert.${a.alertKind as "WinTargetReached"}`)}</Badge>{" "}
                {t(`targets.period.${a.period as "Daily"}`)} · {a.currency} · {t("panel.target")} <Amount value={a.target} /> · {t("panel.actual")} <Amount value={a.actual} signed />
              </li>
            ))}
          </ul>
        </Section>
      ) : null}
      <Section title={t("panel.comparison")} flush>
        <DataGrid<PanelRow>
          label={t("panel.comparison")}
          rows={view?.rows}
          loading={panel.loading}
          rowKey={(r) => `${r.period}-${r.kind}-${r.currency}`}
          columns={[
            { key: "period", header: t("targets.period"), cell: (r) => t(`targets.period.${r.period as "Daily"}`) },
            { key: "kind", header: t("common.kind"), cell: (r) => t(`targets.kind.${r.kind as "WinTarget"}`) },
            { key: "cur", header: t("common.currency"), cell: (r) => <strong>{r.currency}</strong> },
            { key: "target", header: t("panel.target"), align: "end", cell: (r) => <Amount value={r.target} /> },
            { key: "actual", header: t("panel.actual"), align: "end", cell: (r) => <Amount value={r.actual} signed /> },
            { key: "pct", header: t("panel.progress"), cell: (r) => <ProgressRow row={r} /> },
            { key: "status", header: t("common.status"), cell: (r) => <Badge tone={STATUS_TONE[r.status] ?? "neutral"}>{t(`panel.status.${r.status as "Reached"}`)}</Badge> },
          ]}
        />
      </Section>
      <Section title={t("panel.actuals")} flush>
        <DataGrid
          label={t("panel.actuals")}
          density="compact"
          rows={view?.actuals}
          loading={panel.loading}
          rowKey={(a) => `${a.period}-${a.currency}`}
          columns={[
            { key: "period", header: t("targets.period"), cell: (a) => t(`targets.period.${a.period as "Daily"}`) },
            { key: "cur", header: t("common.currency"), cell: (a) => a.currency },
            { key: "res", header: t("daily.casinoResult"), align: "end", cell: (a) => <Amount value={a.casinoResult} signed /> },
          ]}
        />
      </Section>
      <Section
        title={t("targets.proposals")}
        flush
        aside={
          <select aria-label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("targets.allStatuses")}</option>
            {TARGET_STATUSES.map((s) => <option key={s} value={s}>{t(`status.${s}`)}</option>)}
          </select>
        }
      >
        <DataGrid<TargetProposal>
          label={t("targets.proposals")}
          rows={list.items}
          loading={list.loading}
          rowKey={(p) => p.id}
          columns={[
            { key: "period", header: t("targets.period"), cell: (p) => t(`targets.period.${p.period as "Daily"}`) },
            { key: "kind", header: t("common.kind"), cell: (p) => t(`targets.kind.${p.kind as "WinTarget"}`) },
            { key: "cur", header: t("common.currency"), cell: (p) => p.currency },
            { key: "amount", header: t("common.amount"), align: "end", cell: (p) => <Amount value={p.amount} /> },
            { key: "status", header: t("common.status"), cell: (p) => <StatusBadge status={p.status} /> },
            { key: "by", header: t("targets.requestedBy"), cell: (p) => <code>{p.requestedBy.slice(0, 8)}</code> },
            { key: "at", header: t("common.date"), cell: (p) => formatDateTime(locale, p.requestedAt) },
            {
              key: "act",
              header: "",
              cell: (p) =>
                p.status === "Pending" ? (
                  <Can screen={SCREEN} action="approve">
                    <Button size="small" onClick={() => setDialog(p)}>{t("common.decision")}</Button>
                  </Can>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={dialog !== null} title={dialog === "propose" ? t("targets.propose") : t("common.decision")} onClose={close}>
        {dialog === "propose" ? (
          <ProposeForm onCancel={close} onDone={() => { close(); refresh(); }} />
        ) : dialog ? (
          <DecisionForm
            onCancel={close}
            onDone={() => { close(); refresh(); }}
            decide={(approve, reasonCode) => (api) => createReportsService(api).decideTarget(dialog.id, approve, reasonCode)}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function ManagementPanelPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <ManagementContent />
    </ScreenGuard>
  );
}
