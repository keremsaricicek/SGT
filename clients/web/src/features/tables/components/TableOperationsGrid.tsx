"use client";

import { useState } from "react";
import type { ReactNode } from "react";
import { useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { Amount } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import type { ApiCall } from "@/shared/ui/OperationForm";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { KindLabel, StatusBadge } from "@/shared/ui/status";
import type { TableOperation } from "../api/tableService";

interface Props {
  readonly title: string;
  readonly rows: readonly TableOperation[] | undefined;
  readonly loading: boolean;
  readonly error: unknown;
  readonly hasMore: boolean;
  readonly loadingMore: boolean;
  readonly onLoadMore: () => void;
  /** Karar yetkisinin ekran kodu (eylem "approve"). */
  readonly decisionScreen: string;
  readonly decide: (operationId: string, approve: boolean, reasonCode: string) => ApiCall;
  readonly onChanged: () => void;
  /** Satıra özel ek eylem (ör. düzeltme isteği). */
  readonly rowAction?: (op: TableOperation) => ReactNode;
  readonly showDropColumns?: boolean;
}

/** Masa işlemi listesi (fill/credit veya drop): durum, tutar satırları, beklenen/fark, satır içi dört göz kararı. */
export function TableOperationsGrid({ title, rows, loading, error, hasMore, loadingMore, onLoadMore, decisionScreen, decide, onChanged, rowAction, showDropColumns }: Props) {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [deciding, setDeciding] = useState<TableOperation | null>(null);
  const columns = [
    { key: "table", header: t("tbl.table"), cell: (op: TableOperation) => <strong>{op.tableCode}</strong> },
    { key: "kind", header: t("common.kind"), cell: (op: TableOperation) => <KindLabel kind={op.kind} /> },
    { key: "status", header: t("common.status"), cell: (op: TableOperation) => <StatusBadge status={op.status} /> },
    {
      key: "lines",
      header: showDropColumns ? t("tbl.counted") : t("common.linesTitle"),
      cell: (op: TableOperation) =>
        op.lines.map((l, i) => (
          <div key={i} className="tabular">
            {t(`instrument.${l.instrument as "Cash"}`)} {l.currency} <Amount value={l.amount} />
          </div>
        )),
    },
    ...(showDropColumns
      ? [
          {
            key: "expected",
            header: t("tbl.expected"),
            cell: (op: TableOperation) =>
              (op.expectedLines ?? []).map((l, i) => (
                <div key={i} className="tabular">
                  {l.currency} <Amount value={l.amount} />
                </div>
              )),
          },
          {
            key: "variance",
            header: t("tbl.variance"),
            cell: (op: TableOperation) => (
              <>
                {op.countResults.map((c, i) => (
                  <div key={i} className="tabular">
                    {c.currency} <Amount value={c.variance} signed />
                  </div>
                ))}
                {op.varianceFlagged ? <Badge tone="danger">{t("tbl.flagged")}</Badge> : null}
              </>
            ),
          },
        ]
      : []),
    { key: "note", header: t("common.note"), className: "wrap", cell: (op: TableOperation) => op.note || "—" },
    { key: "at", header: t("common.requestedAt"), cell: (op: TableOperation) => formatDateTime(locale, op.requestedAt) },
    {
      key: "actions",
      header: <span className="visually-hidden">{t("common.decision")}</span>,
      className: "actions",
      cell: (op: TableOperation) => (
        <>
          {op.status === "Pending" && policy.can(decisionScreen, "approve") ? (
            <Button size="small" onClick={() => setDeciding(op)}>{t("common.decide")}</Button>
          ) : null}
          {rowAction?.(op)}
        </>
      ),
    },
  ];
  return (
    <>
      <ProblemAlert error={error} />
      <DataGrid<TableOperation> label={title} rows={rows} loading={loading} rowKey={(op) => op.id} columns={columns} />
      <LoadMore show={hasMore} pending={loadingMore} onClick={onLoadMore} />
      <OperationDialog open={deciding !== null} title={t("common.decision")} onClose={() => setDeciding(null)}>
        {deciding ? (
          <DecisionForm
            onCancel={() => setDeciding(null)}
            onDone={() => {
              setDeciding(null);
              onChanged();
            }}
            decide={(approve, reasonCode) => decide(deciding.id, approve, reasonCode)}
          />
        ) : null}
      </OperationDialog>
    </>
  );
}
