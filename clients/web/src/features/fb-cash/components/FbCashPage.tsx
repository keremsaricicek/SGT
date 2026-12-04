"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useMyShift } from "@/shared/cage/useMyShift";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { FbCashReceipt } from "../api/fbCashService";
import { FB_CASH_STATUSES, createFbCashService } from "../api/fbCashService";
import { useFbCash } from "../hooks/useFbCash";

const SCREEN = "cage.fb_cash";
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function ApplyForm({ receipt, defaultShiftId, onCancel, onDone }: { receipt: FbCashReceipt; defaultShiftId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [shiftId, setShiftId] = useState(defaultShiftId);
  return (
    <OperationForm
      submitLabel={t("fbCash.apply")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (GUID.test(shiftId.trim()) ? (api) => createFbCashService(api).apply(receipt.paymentId, shiftId.trim(), reasonCode) : null)}
    >
      <p className="span-all">
        {receipt.currency} <Amount value={receipt.amount} />
      </p>
      <p className="info-note span-all">{t("fbCash.hint")}</p>
      <TextField label={t("common.shift")} value={shiftId} onChange={(e) => setShiftId(e.target.value)} required className="span-all" />
    </OperationForm>
  );
}

function FbCashContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<FbCashReceipt | null>(null);
  const list = useFbCash(status, token);
  const mine = useMyShift();
  const close = () => setActive(null);
  return (
    <Page
      title={t("fbCash.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={<Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={list.error ?? mine.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {FB_CASH_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<FbCashReceipt>
          label={t("fbCash.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(r) => r.paymentId}
          columns={[
            { key: "tab", header: t("fbCash.tab"), cell: (r) => <code>{r.tabId.slice(0, 8)}</code> },
            { key: "amount", header: t("common.amount"), align: "end", cell: (r) => <><span className="muted">{r.currency}</span> <Amount value={r.amount} /></> },
            { key: "status", header: t("common.status"), cell: (r) => <StatusBadge status={r.status} /> },
            { key: "error", header: t("fbCash.errorCode"), cell: (r) => r.errorCode ?? "—" },
            { key: "occurred", header: t("fbCash.occurredAt"), cell: (r) => formatDateTime(locale, r.occurredAt) },
            { key: "resolved", header: t("fbCash.resolvedAt"), cell: (r) => formatDateTime(locale, r.resolvedAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (r) => (r.status === "Pending" && policy.can(SCREEN, "apply") ? <Button size="small" onClick={() => setActive(r)}>{t("fbCash.apply")}</Button> : null),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={t("fbCash.apply")} onClose={close}>
        {active ? (
          <ApplyForm
            receipt={active}
            defaultShiftId={mine.shiftId ?? ""}
            onCancel={close}
            onDone={() => {
              close();
              setToken((n) => n + 1);
            }}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function FbCashPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <FbCashContent />
    </ScreenGuard>
  );
}
