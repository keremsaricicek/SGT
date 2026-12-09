"use client";

import { useState } from "react";
import { useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField } from "@/shared/ui/form";
import { Amount, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { KindLabel, StatusBadge } from "@/shared/ui/status";
import { createVaultService, decisionScreen } from "../api/vaultService";
import type { VaultKind, VaultLine, VaultOperation } from "../api/types";
import { DECISION_STATUSES } from "../api/types";
import { useVaultOperations } from "../hooks/useVault";

function Lines({ lines }: { lines: readonly VaultLine[] }) {
  const { t } = useI18n();
  return (
    <>
      {lines.map((line, i) => (
        <div key={i} className="tabular">
          {t(`instrument.${line.instrument as "Cash"}`)} {line.currency} <Amount value={line.amount} />
        </div>
      ))}
    </>
  );
}

interface Props {
  /** Bu ekranın gösterdiği işlem türleri. */
  readonly kinds: readonly VaultKind[];
  readonly title: string;
  /** Dışarıdan tetiklenen yenileme (istek gönderilince sayaç artar). */
  readonly refreshToken: number;
  readonly onChanged: () => void;
}

/** Ana kasa işlem listesi: durum/tür süzgeci, satır içi karar penceresi, sayım farkı. */
export function VaultOperationsGrid({ kinds, title, refreshToken, onChanged }: Props) {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("");
  const [kind, setKind] = useState("");
  const [deciding, setDeciding] = useState<VaultOperation | null>(null);
  const list = useVaultOperations(`${status}#${refreshToken}`, kinds, kind);

  return (
    <Section title={title} aside={list.items ? t("common.records", { count: list.items.length }) : null} flush>
      <div className="grid-filter">
        <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
          <option value="">{t("common.all")}</option>
          {DECISION_STATUSES.map((s) => (
            <option key={s} value={s}>
              {t(`status.${s}`)}
            </option>
          ))}
        </SelectField>
        <SelectField label={t("common.kind")} value={kind} onChange={(e) => setKind(e.target.value)}>
          <option value="">{t("common.all")}</option>
          {kinds.map((k) => (
            <option key={k} value={k}>
              {t(`kind.${k}`)}
            </option>
          ))}
        </SelectField>
      </div>
      <ProblemAlert error={list.error} />
      <DataGrid<VaultOperation>
        label={title}
        rows={list.items}
        loading={list.loading}
        rowKey={(op) => op.id}
        columns={[
          { key: "kind", header: t("common.kind"), cell: (op) => <KindLabel kind={op.kind} /> },
          { key: "status", header: t("common.status"), cell: (op) => <StatusBadge status={op.status} /> },
          { key: "lines", header: t("common.linesTitle"), cell: (op) => <Lines lines={op.lines} /> },
          {
            key: "count",
            header: t("vault.countVariance"),
            cell: (op) =>
              op.countResults.map((c, i) => (
                <div key={i} className="tabular">
                  {c.currency} <Amount value={c.variance} signed />
                </div>
              )),
          },
          { key: "note", header: t("common.note"), className: "wrap", cell: (op) => op.note || "—" },
          { key: "at", header: t("common.requestedAt"), cell: (op) => formatDateTime(locale, op.requestedAt) },
          {
            key: "by",
            header: t("common.requestedBy"),
            cell: (op) => <code>{op.requestedBy.slice(0, 8)}</code>,
          },
          {
            key: "actions",
            header: <span className="visually-hidden">{t("common.decision")}</span>,
            className: "actions",
            cell: (op) =>
              op.status === "Pending" && policy.can(decisionScreen(op.kind), "approve") ? (
                <Button size="small" onClick={() => setDeciding(op)}>
                  {t("common.decide")}
                </Button>
              ) : null,
          },
        ]}
      />
      <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      <OperationDialog open={deciding !== null} title={t("common.decision")} onClose={() => setDeciding(null)}>
        {deciding ? (
          <DecisionForm
            onCancel={() => setDeciding(null)}
            onDone={() => {
              setDeciding(null);
              onChanged();
              list.reload();
            }}
            decide={(approve, reasonCode) => (api) => createVaultService(api).decide(deciding.kind, deciding.id, approve, reasonCode)}
          />
        ) : null}
      </OperationDialog>
    </Section>
  );
}
