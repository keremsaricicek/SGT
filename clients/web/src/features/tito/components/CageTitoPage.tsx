"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useMyShift } from "@/shared/cage/useMyShift";
import { clearDecisionLink, useDecisionLink } from "@/shared/navigation/decisionLink";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { Tabs } from "@/shared/ui/Tabs";
import type { SgtApi } from "@/shared/api/client";
import { createTitoService, PAYOUT_STATUSES } from "../api/titoService";
import type { TitoPayout, TitoRedemption } from "../api/titoService";
import { PayoutForm, RedeemDecisionForm, RedeemForm } from "./TitoForms";
import { SCREEN_CAGE_TITO } from "../screens";

type Dialog =
  | { readonly kind: "redeem" | "redeemDecide" | "pay"; readonly id?: string; readonly summary?: string; readonly payout?: TitoPayout }
  | null;

function RedeemTab({ notice, onRedeem }: { notice: string | null; onRedeem: () => void }) {
  const { t } = useI18n();
  return (
    <>
      <p className="hint">{t("tito.redeem.hint")}</p>
      {notice ? <p className="notice" role="status">{notice}</p> : null}
      <div className="form-actions">
        <Can screen={SCREEN_CAGE_TITO} action="redeem">
          <Button icon="add" onClick={onRedeem}>{t("tito.action.redeemRequest")}</Button>
        </Can>
      </div>
    </>
  );
}

function PayoutsTab({ onPay }: { onPay: (payout: TitoPayout) => void }) {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState<string>("Pending");
  const fetchPage = (api: SgtApi, cursor: string | null) => createTitoService(api).payouts(status || null, cursor);
  const list = useCursorList<TitoPayout>(`tito-payouts#${status}`, fetchPage);
  const canPay = policy.can(SCREEN_CAGE_TITO, "redeem");
  return (
    <>
      <p className="hint">{t("tito.payout.hint")}</p>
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
      <ProblemAlert error={list.error} />
      <DataGrid<TitoPayout>
        label={t("tito.payout.title")}
        rows={list.items}
        loading={list.loading}
        rowKey={(p) => p.id}
        columns={[
          { key: "amount", header: t("common.amount"), align: "end", cell: (p) => <><span className="muted">{p.currency}</span> <Amount value={p.amount} /></> },
          { key: "occurred", header: t("tito.col.occurredAt"), cell: (p) => formatDateTime(locale, p.occurredAt) },
          { key: "status", header: t("common.status"), cell: (p) => <StatusBadge status={p.status} /> },
          { key: "error", header: t("tito.col.error"), cell: (p) => p.errorCode ?? "—" },
          {
            key: "actions",
            header: <span className="visually-hidden">{t("common.operations")}</span>,
            className: "actions",
            cell: (p) => (p.status === "Pending" && canPay ? <Button size="small" onClick={() => onPay(p)}>{t("tito.action.pay")}</Button> : null),
          },
        ]}
      />
      <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
    </>
  );
}

function CageTitoContent() {
  const { t } = useI18n();
  const mine = useMyShift();
  const [picked, setPicked] = useState<Dialog>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [token, setToken] = useState(0);
  const { policy } = useAccess();
  const link = useDecisionLink();
  const canApprove = policy.can(SCREEN_CAGE_TITO, "approve");

  // Onay kutusundan gelen bozdurma kararı: yetki varsa karar penceresi açılır (bağlantı kapanınca düşer).
  const fromLink: Dialog = link && canApprove ? { kind: "redeemDecide", id: link.id, summary: link.summary } : null;
  const dialog = picked ?? fromLink;
  const setDialog = setPicked;

  const closeDialog = () => {
    setPicked(null);
    clearDecisionLink();
  };
  const done = () => {
    closeDialog();
    setToken((n) => n + 1);
  };

  const redeemLabel = (result: TitoRedemption) => (result.needsApproval ? t("tito.redeem.needsApproval") : t("tito.redeem.done"));

  return (
    <Page title={t("tito.title")} actions={<Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>}>
      <ProblemAlert error={mine.error} />
      <Section flush>
        <Tabs
          label={t("screen.cage.tito")}
          tabs={[
            {
              id: "redeem",
              label: t("tito.tabs.redeem"),
              content: (
                <RedeemTab notice={notice} onRedeem={() => setDialog({ kind: "redeem" })} />
              ),
            },
            { id: "payouts", label: t("tito.tabs.payouts"), flush: true, content: <PayoutsTab key={token} onPay={(payout) => setDialog({ kind: "pay", payout })} /> },
          ]}
        />
      </Section>

      <OperationDialog
        open={dialog !== null}
        title={dialog ? dialogTitle(dialog, t) : ""}
        onClose={closeDialog}
      >
        {dialog?.kind === "redeem" ? (
          <RedeemForm
            onCancel={closeDialog}
            onDone={(result) => {
              setNotice(result ? redeemLabel(result as TitoRedemption) : null);
              done();
            }}
          />
        ) : null}
        {dialog?.kind === "redeemDecide" && dialog.id ? (
          <RedeemDecisionForm ticketId={dialog.id} summary={dialog.summary ?? ""} onCancel={closeDialog} onDone={done} />
        ) : null}
        {dialog?.kind === "pay" && dialog.payout ? (
          <PayoutForm payout={dialog.payout} defaultShiftId={mine.shiftId ?? ""} onCancel={closeDialog} onDone={done} />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

function dialogTitle(dialog: NonNullable<Dialog>, t: ReturnType<typeof useI18n>["t"]): string {
  switch (dialog.kind) {
    case "redeem":
      return t("tito.redeem.title");
    case "redeemDecide":
      return t("tito.redeemDecide.title");
    case "pay":
      return t("tito.payout.pay");
  }
}

export function CageTitoPage() {
  return (
    <ScreenGuard screen={SCREEN_CAGE_TITO}>
      <CageTitoContent />
    </ScreenGuard>
  );
}
