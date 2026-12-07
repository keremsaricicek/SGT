"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { clearDecisionLink, useDecisionLink } from "@/shared/navigation/decisionLink";
import { formatDateTime } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { Tabs } from "@/shared/ui/Tabs";
import { createTitoService, TITO_STATUSES } from "../api/titoService";
import type { ExpireTitoReport, TitoStatusCode, TitoTicket } from "../api/titoService";
import { ExpireForm, IssueTicketForm, MachineRedeemForm, VoidRequestForm } from "./TitoForms";
import { TicketDecisionForm } from "./TicketDecisionForm";
import { DECISION_PATHS } from "../api/decisionLookup";
import { decidableIds } from "@/shared/approvals/approvalsService";
import { TitoReconciliation } from "./TitoReconciliation";
import { SCREEN_SLOT_TITO } from "../screens";

type Dialog =
  | { readonly kind: "issue" | "machine" | "expire" }
  | { readonly kind: "void"; readonly ticketId: string }
  | { readonly kind: "voidDecide"; readonly ticketId: string }
  | null;

const TONES: Partial<Record<TitoStatusCode, "warning" | "danger" | "success" | "info">> = {
  Issued: "info",
  VoidPending: "warning",
  RedeemApproval: "warning",
  RedeemPending: "warning",
  Expired: "danger",
  Voided: "danger",
  Redeemed: "success",
  RedeemedAtMachine: "success",
};

function TicketStatus({ status }: { status: string }) {
  const { t } = useI18n();
  const known = (TITO_STATUSES as readonly string[]).includes(status);
  return <Badge tone={known ? TONES[status as TitoStatusCode] : undefined}>{known ? t(`tito.status.${status as TitoStatusCode}`) : status}</Badge>;
}

function TicketsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("");
  const [token, setToken] = useState(0);
  const [picked, setPicked] = useState<Dialog>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const tickets = useApiQuery(`slot/tito#${status}#${token}`, (api) => createTitoService(api).list((status || null) as TitoStatusCode | null));
  const link = useDecisionLink();
  const canVoidApprove = policy.can(SCREEN_SLOT_TITO, "void_approve");
  // Karar düğmesi yalnız karar verilebilir (kendi açmadığı) bekleyen iptal talepleri için gösterilir.
  const decidable = useApiQuery(canVoidApprove ? "approvals/decidable#Slot#void" : null, (api) => decidableIds(api, "Slot", DECISION_PATHS.void));

  // Onay kutusundan gelen iptal kararı: yetki varsa karar penceresi açılır (bağlantı kapanınca düşer).
  const fromLink: Dialog = link && canVoidApprove ? { kind: "voidDecide", ticketId: link.id } : null;
  const dialog = picked ?? fromLink;
  const setDialog = setPicked;

  const closeDialog = () => {
    setPicked(null);
    clearDecisionLink();
  };
  const refresh = () => setToken((n) => n + 1);
  const done = () => {
    closeDialog();
    refresh();
  };

  const ticketsTab = (
    <>
      <div className="grid-filter">
        <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
          <option value="">{t("common.all")}</option>
          {TITO_STATUSES.map((s) => (
            <option key={s} value={s}>
              {t(`tito.status.${s}`)}
            </option>
          ))}
        </SelectField>
      </div>
      <DataGrid<TitoTicket>
        label={t("tito.title")}
        rows={tickets.data}
        loading={tickets.loading}
        rowKey={(r) => r.ticketId}
        columns={[
          { key: "validation", header: t("tito.col.validation"), cell: (r) => r.validationNumber },
          { key: "asset", header: t("tito.col.asset"), cell: (r) => r.assetNumber },
          { key: "amount", header: t("common.amount"), align: "end", cell: (r) => <><span className="muted">{r.currency}</span> <Amount value={r.amount} /></> },
          { key: "status", header: t("common.status"), cell: (r) => <TicketStatus status={r.status} /> },
          { key: "issuedAt", header: t("tito.col.issuedAt"), cell: (r) => formatDateTime(locale, r.issuedAt) },
          { key: "expiresAt", header: t("tito.col.expiresAt"), cell: (r) => formatDateTime(locale, r.expiresAt) },
          { key: "machine", header: t("tito.col.machine"), cell: (r) => r.machineAsset ?? "—" },
          {
            key: "actions",
            header: <span className="visually-hidden">{t("common.operations")}</span>,
            className: "actions",
            cell: (r) => (
              <>
                {r.status === "Issued" ? (
                  <Can screen={SCREEN_SLOT_TITO} action="void">
                    <Button size="small" onClick={() => setDialog({ kind: "void", ticketId: r.ticketId })}>{t("tito.action.voidRequest")}</Button>
                  </Can>
                ) : null}
                {r.status === "VoidPending" && decidable.data?.has(r.ticketId) ? (
                  <Can screen={SCREEN_SLOT_TITO} action="void_approve">
                    <Button size="small" onClick={() => setDialog({ kind: "voidDecide", ticketId: r.ticketId })}>
                      {t("tito.action.voidDecide")}
                    </Button>
                  </Can>
                ) : null}
              </>
            ),
          },
        ]}
      />
    </>
  );

  return (
    <Page
      title={t("tito.title")}
      meta={tickets.data ? t("common.records", { count: tickets.data.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_SLOT_TITO} action="issue_manual">
            <Button icon="add" onClick={() => setDialog({ kind: "issue" })}>{t("tito.action.issue")}</Button>
          </Can>
          <Can screen={SCREEN_SLOT_TITO} action="machine_redeem">
            <Button onClick={() => setDialog({ kind: "machine" })}>{t("tito.action.machineRedeem")}</Button>
          </Can>
          <Can screen={SCREEN_SLOT_TITO} action="expire">
            <Button onClick={() => setDialog({ kind: "expire" })}>{t("tito.action.expire")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => refresh()}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={tickets.error} />
      {notice ? <p className="notice" role="status">{notice}</p> : null}
      <Section flush>
        <Tabs
          label={t("tito.title")}
          tabs={[
            { id: "tickets", label: t("tito.tabs.tickets"), flush: true, content: ticketsTab },
            { id: "reconciliation", label: t("tito.tabs.reconciliation"), flush: true, content: <TitoReconciliation /> },
          ]}
        />
      </Section>

      <OperationDialog open={dialog !== null} title={dialogTitle(dialog, t)} onClose={closeDialog}>
        {dialog?.kind === "issue" ? <IssueTicketForm onCancel={closeDialog} onDone={done} /> : null}
        {dialog?.kind === "machine" ? <MachineRedeemForm onCancel={closeDialog} onDone={done} /> : null}
        {dialog?.kind === "expire" ? (
          <ExpireForm
            onCancel={closeDialog}
            onDone={(result) => {
              const report = result as ExpireTitoReport | undefined;
              if (report) setNotice(`${t("tito.expire.result", { count: String(report.expired) })}${report.moreRemaining ? ` ${t("tito.expire.more")}` : ""}`);
              done();
            }}
          />
        ) : null}
        {dialog?.kind === "void" ? <VoidRequestForm ticketId={dialog.ticketId} onCancel={closeDialog} onDone={done} /> : null}
        {dialog?.kind === "voidDecide" ? <TicketDecisionForm kind="void" ticketId={dialog.ticketId} onCancel={closeDialog} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

function dialogTitle(dialog: Dialog, t: ReturnType<typeof useI18n>["t"]): string {
  if (!dialog) return "";
  switch (dialog.kind) {
    case "issue":
      return t("tito.issue.title");
    case "machine":
      return t("tito.machine.title");
    case "expire":
      return t("tito.expire.title");
    case "void":
      return t("tito.void.title");
    case "voidDecide":
      return t("tito.voidDecide.title");
  }
}

export function TitoTicketsPage() {
  return (
    <ScreenGuard screen={SCREEN_SLOT_TITO}>
      <TicketsContent />
    </ScreenGuard>
  );
}
