"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { ShiftSelectField } from "@/shared/cage/ShiftSelectField";
import { useMyShift } from "@/shared/cage/useMyShift";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { createHandpayPayoutService } from "../api/slotOpsService";
import type { HandpayPayout } from "../api/slotOpsService";
import { SCREEN_CAGE_HANDPAY } from "../screens";

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const PAYOUT_STATUSES = ["Pending", "Applied", "Rejected"] as const;

function PayForm({ payout, defaultShiftId, onCancel, onDone }: { payout: HandpayPayout; defaultShiftId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [shiftId, setShiftId] = useState(defaultShiftId);
  return (
    <OperationForm
      submitLabel={t("cage.handpay.pay")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (GUID.test(shiftId.trim()) ? (api) => createHandpayPayoutService(api).pay(payout.id, shiftId.trim(), reasonCode) : null)}
    >
      <p className="span-all">
        {payout.currency} <Amount value={payout.amount} />
      </p>
      <ShiftSelectField value={shiftId} onChange={setShiftId} />
      <p className="hint span-all">{t("cage.handpay.hint")}</p>
    </OperationForm>
  );
}

function CageHandpayContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState<string>("Pending");
  const [payout, setPayout] = useState<HandpayPayout | null>(null);
  const mine = useMyShift();
  const list = useApiQuery(`cage/handpay-payouts#${status}`, (api) => createHandpayPayoutService(api).list(status || null));
  const close = () => setPayout(null);
  const done = () => {
    close();
    list.reload();
  };
  const canPay = policy.can(SCREEN_CAGE_HANDPAY, "pay");

  return (
    <Page
      title={t("cage.handpay.title")}
      meta={list.data ? t("common.records", { count: list.data.length }) : null}
      actions={<Button icon="refresh" onClick={() => list.reload()}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={list.error ?? mine.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {PAYOUT_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<HandpayPayout>
          label={t("cage.handpay.title")}
          rows={list.data}
          loading={list.loading}
          rowKey={(p) => p.id}
          columns={[
            { key: "amount", header: t("common.amount"), align: "end", cell: (p) => <><span className="muted">{p.currency}</span> <Amount value={p.amount} /></> },
            { key: "occurred", header: t("slot.jackpot.occurredAt"), cell: (p) => formatDateTime(locale, p.occurredAt) },
            { key: "status", header: t("common.status"), cell: (p) => <StatusBadge status={p.status} /> },
            { key: "error", header: t("cage.handpay.error"), cell: (p) => p.errorCode ?? "—" },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (p) =>
                p.status === "Pending" && canPay ? (
                  <Button size="small" onClick={() => setPayout(p)}>{t("cage.handpay.pay")}</Button>
                ) : null,
            },
          ]}
        />
      </Section>

      <OperationDialog open={payout !== null} title={t("cage.handpay.payTitle")} onClose={close}>
        {payout ? <PayForm payout={payout} defaultShiftId={mine.shiftId ?? ""} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function CageHandpayPage() {
  return (
    <ScreenGuard screen={SCREEN_CAGE_HANDPAY}>
      <CageHandpayContent />
    </ScreenGuard>
  );
}
