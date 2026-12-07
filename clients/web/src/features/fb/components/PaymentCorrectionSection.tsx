"use client";

import { useState } from "react";
import { Can, useAccess } from "@/shared/access/AccessProvider";
import { newRequestId } from "@/shared/format/decimal";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { Amount, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createPaymentCorrectionService } from "../api/paymentCorrectionService";
import type { PaymentCorrection } from "../api/paymentCorrectionService";
import type { Tab, TabPayment } from "../api/types";
import { SCREEN_TABS } from "./screens";

function CorrectForm({ tab, payment, onCancel, onDone }: { tab: Tab; payment: TabPayment; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [note, setNote] = useState("");
  const [requestId] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("fb.correction.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (note.trim() ? (api) => createPaymentCorrectionService(api).request(tab.id, payment.id, requestId, note.trim(), reasonCode) : null)}
    >
      <p className="info-note span-all">{t("fb.correction.hint")}</p>
      <p className="span-all">
        <span className="muted">{tab.currency}</span> <Amount value={payment.amount} />
      </p>
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} required />
    </OperationForm>
  );
}

/** Kapalı adisyonda Comp ödemesi düzeltme talepleri ve onayı (dört göz). Yetkisi olmayan düğmeleri görmez. */
export function PaymentCorrectionSection({ tab, onChanged }: { tab: Tab | undefined; onChanged: () => void }) {
  const { t } = useI18n();
  const { policy } = useAccess();
  const [token, setToken] = useState(0);
  const [target, setTarget] = useState<TabPayment | null>(null);
  const tabId = tab?.id ?? "";
  const corrections = useApiQuery(tab ? `fb/tabs/${tabId}/corrections#${token}` : null, (api) => createPaymentCorrectionService(api).list(tabId));
  const reload = () => {
    setToken((n) => n + 1);
    onChanged();
  };
  const amountOf = (paymentId: string) => tab?.payments.find((p) => p.id === paymentId);
  const comps = tab && tab.status !== "Open" ? tab.payments.filter((p) => p.method === "Comp") : [];
  const hasAny = comps.length > 0 || (corrections.data ?? []).length > 0;
  if (!tab || !hasAny) return null;
  return (
    <Section title={t("fb.correction.title")} flush>
      <ProblemAlert error={corrections.error} />
      {comps.length > 0 ? (
        <div className="row-actions">
          {comps.map((p) => (
            <Can key={p.id} screen={SCREEN_TABS} action="correct_payment">
              <Button size="small" onClick={() => setTarget(p)}>
                {t("fb.correction.request")} · <Amount value={p.amount} />
              </Button>
            </Can>
          ))}
        </div>
      ) : null}
      <DataGrid<PaymentCorrection>
        label={t("fb.correction.title")}
        rows={corrections.data}
        loading={corrections.loading}
        rowKey={(c) => c.id}
        columns={[
          { key: "amount", header: t("common.amount"), align: "end", cell: (c) => { const p = amountOf(c.paymentId); return p ? <Amount value={p.amount} /> : "—"; } },
          { key: "note", header: t("common.note"), className: "wrap", cell: (c) => c.note },
          { key: "status", header: t("common.status"), cell: (c) => <StatusBadge status={c.status} /> },
          {
            key: "actions",
            header: <span className="visually-hidden">{t("common.operations")}</span>,
            className: "actions",
            cell: (c) =>
              c.status === "Pending" && policy.can(SCREEN_TABS, "approve_payment_correction") ? (
                <span className="row-actions">
                  <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createPaymentCorrectionService(api).decide(tab.id, c.id, true, rc)} onDone={reload} />
                  <ActionButton label={t("common.reject")} call={(rc) => (api) => createPaymentCorrectionService(api).decide(tab.id, c.id, false, rc)} onDone={reload} />
                </span>
              ) : null,
          },
        ]}
      />
      <OperationDialog open={target !== null} title={t("fb.correction.request")} onClose={() => setTarget(null)}>
        {target ? <CorrectForm tab={tab} payment={target} onCancel={() => setTarget(null)} onDone={() => { setTarget(null); reload(); }} /> : null}
      </OperationDialog>
    </Section>
  );
}
