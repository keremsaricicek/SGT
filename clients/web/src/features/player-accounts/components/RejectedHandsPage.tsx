"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { RejectedHand } from "../api/playerAccountsService";
import { REJECTED_HAND_STATUSES, createPlayerAccountsService } from "../api/playerAccountsService";
import { useRejectedHands } from "../hooks/usePlayerAccounts";
import { SCREEN_REJECTS } from "./screens";

function RejectedHandsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("Retryable");
  const [token, setToken] = useState(0);
  const [target, setTarget] = useState<RejectedHand | null>(null);
  const list = useRejectedHands(status, token);
  const canReapply = policy.can(SCREEN_REJECTS, "reapply");

  return (
    <Page
      title={t("accounts.rejected")}
      meta={t("accounts.rejectedHint")}
      actions={<Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={list.error} />
      <Section aside={list.items ? t("common.records", { count: list.items.length }) : null} flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {REJECTED_HAND_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<RejectedHand>
          label={t("accounts.rejected")}
          rows={list.items}
          loading={list.loading}
          rowKey={(h) => h.requestId}
          columns={[
            { key: "at", header: t("accounts.handTime"), cell: (h) => formatDateTime(locale, h.occurredAt) },
            { key: "table", header: t("accounts.table"), cell: (h) => h.tableCode },
            { key: "player", header: t("common.player"), cell: (h) => <code>{h.playerId.slice(0, 8)}</code> },
            { key: "currency", header: t("common.currency"), cell: (h) => h.currency },
            { key: "delta", header: t("accounts.chipDelta"), align: "end", cell: (h) => <Amount value={h.chipDelta} signed /> },
            { key: "error", header: t("accounts.errorCode"), cell: (h) => <code>{h.errorCode}</code> },
            { key: "status", header: t("common.status"), cell: (h) => <StatusBadge status={h.status} /> },
            { key: "resolved", header: t("accounts.resolvedAt"), cell: (h) => formatDateTime(locale, h.resolvedAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("action.reapply")}</span>,
              className: "actions",
              cell: (h) =>
                canReapply && h.status === "Retryable" ? (
                  <Button size="small" onClick={() => setTarget(h)}>{t("action.reapply")}</Button>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={target !== null} title={t("action.reapply")} onClose={() => setTarget(null)}>
        {target ? (
          <OperationForm
            submitLabel={t("action.reapply")}
            onCancel={() => setTarget(null)}
            onDone={() => {
              setTarget(null);
              setToken((n) => n + 1);
            }}
            build={(reasonCode) => (api) => createPlayerAccountsService(api).reapply(target.requestId, reasonCode)}
          >
            <p className="span-all">
              {target.tableCode} · {target.currency} <Amount value={target.chipDelta} signed /> · <code>{target.errorCode}</code>
            </p>
          </OperationForm>
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function RejectedHandsPage() {
  return (
    <ScreenGuard screen={SCREEN_REJECTS}>
      <RejectedHandsContent />
    </ScreenGuard>
  );
}
