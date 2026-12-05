"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useMyShift } from "@/shared/cage/useMyShift";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { CashCompPayout } from "../api/cashCompsService";
import { CASH_COMP_STATUSES, createCashCompsService } from "../api/cashCompsService";
import { useCashComps } from "../hooks/useCashComps";

const SCREEN = "cage.comp_payout";
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

type Active = { readonly mode: "pay" | "decide"; readonly comp: CashCompPayout } | null;

function PayForm({ comp, defaultShiftId, onCancel, onDone }: { comp: CashCompPayout; defaultShiftId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [shiftId, setShiftId] = useState(defaultShiftId);
  return (
    <OperationForm
      submitLabel={t("cashComps.pay")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (GUID.test(shiftId.trim()) ? (api) => createCashCompsService(api).pay(comp.compId, shiftId.trim(), reasonCode) : null)}
    >
      <p className="span-all">
        {comp.currency} <Amount value={comp.amount} />
      </p>
      <TextField label={t("common.shift")} value={shiftId} onChange={(e) => setShiftId(e.target.value)} required className="span-all" />
    </OperationForm>
  );
}

function CashCompsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<Active>(null);
  const list = useCashComps(status, token);
  const mine = useMyShift();
  const close = () => setActive(null);
  const done = () => {
    close();
    setToken((n) => n + 1);
  };

  return (
    <Page
      title={t("cashComps.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={<Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={list.error ?? mine.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {CASH_COMP_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<CashCompPayout>
          label={t("cashComps.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(c) => c.compId}
          columns={[
            { key: "kind", header: t("common.kind"), cell: (c) => c.kind },
            { key: "player", header: t("common.player"), cell: (c) => <code>{c.playerId.slice(0, 8)}</code> },
            { key: "amount", header: t("common.amount"), align: "end", cell: (c) => <><span className="muted">{c.currency}</span> <Amount value={c.amount} /></> },
            { key: "try", header: t("cashComps.tryAmount"), align: "end", cell: (c) => <Amount value={c.tryAmount} /> },
            { key: "status", header: t("common.status"), cell: (c) => <StatusBadge status={c.status} /> },
            { key: "granted", header: t("cashComps.grantedAt"), cell: (c) => formatDateTime(locale, c.grantedAt) },
            { key: "paid", header: t("cashComps.paidAt"), cell: (c) => formatDateTime(locale, c.paidAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (c) => (
                <>
                  {c.status === "Pending" && policy.can(SCREEN, "pay") ? (
                    <Button size="small" onClick={() => setActive({ mode: "pay", comp: c })}>{t("cashComps.pay")}</Button>
                  ) : null}
                  {c.status === "AwaitingApproval" && policy.can(SCREEN, "approve") ? (
                    <Button size="small" onClick={() => setActive({ mode: "decide", comp: c })}>{t("common.decide")}</Button>
                  ) : null}
                </>
              ),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={active?.mode === "pay" ? t("cashComps.pay") : t("common.decision")} onClose={close}>
        {active?.mode === "pay" ? <PayForm comp={active.comp} defaultShiftId={mine.shiftId ?? ""} onCancel={close} onDone={done} /> : null}
        {active?.mode === "decide" ? (
          <DecisionForm
            onCancel={close}
            onDone={done}
            decide={(approve, reasonCode) => (api) => createCashCompsService(api).decide(active.comp.compId, approve, reasonCode)}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function CashCompsPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <CashCompsContent />
    </ScreenGuard>
  );
}
