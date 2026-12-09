"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useApi } from "@/shared/api/ApiProvider";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { todayLocal } from "@/shared/format/format";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createReportCenterService, EXPORT_FORMATS, REPORT_CODES } from "../api/reportCenterService";
import type { ExportJobView, ReportCode, ReportPage } from "../api/reportCenterService";
import { REPORT_SCREEN, SCREEN_REPORT_EXPORT } from "./screens";
import { label } from "@/shared/i18n/dynamicLabel";
import { RevenueSummaryCards } from "./RevenueSummaryCards";

const PAGE_SIZE = 50;
/** Özet kartı olan raporlar: özet, dönemin tüm satırlarından hesaplanır (sunucu en çok 500 satır verir). */
const SUMMARY_CODES: readonly ReportCode[] = ["hotel-revenue-mgmt", "hotel-pickup"];
const SUMMARY_PAGE_SIZE = 500;
const MAX_SUMMARY_PAGES = 20;

type Summary = { readonly code: ReportCode; readonly columns: ReportPage["columns"]; readonly rows: string[][] };

/** Tarih aralığı zorunludur: başlangıç bitişten sonra olamaz ve boş bırakılamaz. */
export function validRange(from: string, to: string): boolean {
  return Boolean(from && to && from <= to);
}

function ExportPanel({ code, from, to }: { code: ReportCode; from: string; to: string }) {
  const { t } = useI18n();
  const api = useApi();
  const [format, setFormat] = useState<string>(EXPORT_FORMATS[0]);
  const [job, setJob] = useState<ExportJobView | null>(null);
  const [error, setError] = useState<unknown>(null);
  const requestId = useRequestId(JSON.stringify([code, from, to, format]));

  const refresh = async (jobId: string) => {
    try {
      setJob(await api.run((a) => createReportCenterService(a).exportJob(jobId)));
    } catch (e: unknown) {
      setError(e);
    }
  };

  const download = async () => {
    if (!job) return;
    try {
      const blob = await api.run((a) => createReportCenterService(a).downloadExport(job.id));
      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      link.download = `${code}-${from}-${to}.${format === "Csv" ? "csv" : format === "Xlsx" ? "xlsx" : "pdf"}`;
      link.click();
      URL.revokeObjectURL(url);
    } catch (e: unknown) {
      setError(e);
    }
  };

  return (
    <Section title={t("report.export.title")}>
      <OperationForm
        submitLabel={t("report.export.request")}
        onCancel={() => setJob(null)}
        onDone={(result) => {
          const created = result as { id?: string } | undefined;
          if (created?.id) void refresh(created.id);
        }}
        build={(reasonCode) =>
          validRange(from, to)
            ? (a) => createReportCenterService(a).requestExport({ requestId, reportCode: code, from, to, format, reasonCode })
            : null
        }
      >
        <SelectField label={t("report.export.format")} value={format} onChange={(e) => setFormat(e.target.value)} required>
          {EXPORT_FORMATS.map((f) => (
            <option key={f} value={f}>{t(`report.export.format.${f}`)}</option>
          ))}
        </SelectField>
      </OperationForm>
      <ProblemAlert error={error} />
      {job ? (
        <p className="row-actions">
          <span>{t("report.export.status")}: {label(t, `report.export.state.${job.status}`)}</span>
          <Button size="small" onClick={() => void refresh(job.id)}>{t("common.refresh")}</Button>
          {job.hasFile ? <Button size="small" variant="primary" onClick={() => void download()}>{t("report.export.download")}</Button> : null}
        </p>
      ) : null}
    </Section>
  );
}

function ReportContent() {
  const { t } = useI18n();
  const { policy } = useAccess();
  const api = useApi();
  const today = todayLocal();
  const monthStart = `${today.slice(0, 8)}01`;
  const available = REPORT_CODES.filter((code) => policy.canView(REPORT_SCREEN[code]));
  const [code, setCode] = useState<ReportCode | "">(available[0] ?? "");
  const [from, setFrom] = useState(monthStart);
  const [to, setTo] = useState(today);
  const [page, setPage] = useState(1);
  const [report, setReport] = useState<ReportPage | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [loading, setLoading] = useState(false);
  const [summary, setSummary] = useState<Summary | null>(null);

  /** Özet için dönemin tüm satırlarını birleştirir (sayfa başına en çok 500 satır, en çok MAX_SUMMARY_PAGES sayfa). */
  const loadSummary = async (target: ReportCode): Promise<Summary> => {
    const first = await api.run((a) => createReportCenterService(a).report(target, { from, to, page: 1, pageSize: SUMMARY_PAGE_SIZE }));
    const rows = [...first.rows];
    const total = Number(first.totalRows);
    for (let p = 2; rows.length < total && p <= MAX_SUMMARY_PAGES; p++) {
      const next = await api.run((a) => createReportCenterService(a).report(target, { from, to, page: p, pageSize: SUMMARY_PAGE_SIZE }));
      rows.push(...next.rows);
    }
    return { code: target, columns: first.columns, rows };
  };

  const load = async (target = 1) => {
    if (!code || !validRange(from, to)) return;
    setLoading(true);
    setError(null);
    try {
      const data = await api.run((a) => createReportCenterService(a).report(code, { from, to, page: target, pageSize: PAGE_SIZE }));
      setReport(data);
      setPage(target);
      if (!SUMMARY_CODES.includes(code)) setSummary(null);
      else if (target === 1) setSummary(await loadSummary(code));
    } catch (e: unknown) {
      setReport(null);
      setError(e);
    } finally {
      setLoading(false);
    }
  };

  const totalPages = report ? Math.max(1, Math.ceil(Number(report.totalRows) / PAGE_SIZE)) : 1;
  return (
    <Page title={t("screen.report.export")}>
      <ProblemAlert error={error} />
      <Section>
        <div className="grid-filter">
          <SelectField label={t("report.center.report")} value={code} onChange={(e) => { setCode(e.target.value as ReportCode); setReport(null); setSummary(null); }} required>
            {available.map((c) => (
              <option key={c} value={c}>{t(`report.code.${c}`)}</option>
            ))}
          </SelectField>
          <TextField label={t("common.from")} type="date" value={from} onChange={(e) => setFrom(e.target.value)} required />
          <TextField label={t("common.to")} type="date" value={to} onChange={(e) => setTo(e.target.value)} required />
          <Button icon="search" onClick={() => void load(1)} disabled={!code || !validRange(from, to) || loading}>{t("report.center.show")}</Button>
        </div>
        {!validRange(from, to) ? <p className="field-error">{t("report.center.range")}</p> : null}
      </Section>
      {report && summary && summary.code === code ? (
        <RevenueSummaryCards code={summary.code as "hotel-revenue-mgmt" | "hotel-pickup"} columns={summary.columns} rows={summary.rows} />
      ) : null}
      {report ? (
        <Section flush title={report.title} aside={t("common.records", { count: Number(report.totalRows) })}>
          <DataGrid<string[]>
            label={report.title}
            rows={report.rows}
            rowKey={(row) => row.join("|")}
            density="compact"
            columns={report.columns.map((column, index) => ({
              key: column.key,
              header: column.title,
              align: column.numeric ? "end" : undefined,
              cell: (row: string[]) => row[index] ?? "",
            }))}
          />
          <div className="row-actions">
            <Button size="small" disabled={page <= 1 || loading} onClick={() => void load(page - 1)}>{t("report.center.prev")}</Button>
            <span>{page} / {totalPages}</span>
            <Button size="small" disabled={page >= totalPages || loading} onClick={() => void load(page + 1)}>{t("report.center.next")}</Button>
          </div>
        </Section>
      ) : null}
      {code && validRange(from, to) && policy.can(SCREEN_REPORT_EXPORT, "run") ? <ExportPanel code={code} from={from} to={to} /> : null}
    </Page>
  );
}

export function ReportCenterPage() {
  return (
    <ScreenGuard screen="report.export">
      <ReportContent />
    </ScreenGuard>
  );
}
