"use client";

import Link from "next/link";
import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useMyShift } from "@/shared/cage/useMyShift";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { Icon } from "@/shared/ui/Icon";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { KindLabel, StatusBadge } from "@/shared/ui/status";
import type { AccountTransaction } from "../api/playerAccountsService";
import { ACCOUNT_TRANSACTION_KINDS, createPlayerAccountsService, decisionScreenFor } from "../api/playerAccountsService";
import { useAccountTransactions, usePlayerAccount } from "../hooks/usePlayerAccounts";
import { CageForm, DiscountForm, PlaqueForm } from "./AccountForms";
import { SCREEN_ACCOUNT, SCREEN_BUYIN, SCREEN_CASHOUT, SCREEN_DISCOUNT, SCREEN_PLAQUE } from "./screens";

type Dialogs = "buyIn" | "cashOut" | "plaque" | "discount" | { readonly decide: AccountTransaction } | null;

function dialogTitle(dialog: Dialogs, t: ReturnType<typeof useI18n>["t"]): string {
  if (dialog === null) return "";
  if (typeof dialog === "object") return t("common.decision");
  return { buyIn: t("kind.BuyIn"), cashOut: t("kind.CashOut"), plaque: t("kind.PlaqueExchange"), discount: t("accounts.requestDiscount") }[dialog];
}

function AccountContent({ playerId }: { playerId: string }) {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [dialog, setDialog] = useState<Dialogs>(null);
  const [kind, setKind] = useState("");
  const [token, setToken] = useState(0);
  const account = usePlayerAccount(playerId, token);
  const transactions = useAccountTransactions(playerId, kind, token);
  const mine = useMyShift();
  const close = () => setDialog(null);
  const done = () => {
    close();
    setToken((n) => n + 1);
  };

  return (
    <Page
      title={t("accounts.title")}
      meta={<code>{playerId.slice(0, 8)}</code>}
      actions={
        <>
          <Can screen={SCREEN_BUYIN} action="record">
            <Button icon="add" onClick={() => setDialog("buyIn")}>{t("kind.BuyIn")}</Button>
          </Can>
          <Can screen={SCREEN_PLAQUE} action="exchange">
            <Button icon="add" onClick={() => setDialog("plaque")}>{t("kind.PlaqueExchange")}</Button>
          </Can>
          <Can screen={SCREEN_CASHOUT} action="execute">
            <Button icon="add" onClick={() => setDialog("cashOut")}>{t("kind.CashOut")}</Button>
          </Can>
          <Can screen={SCREEN_DISCOUNT} action="request">
            <Button icon="add" onClick={() => setDialog("discount")}>{t("kind.Discount")}</Button>
          </Can>
          <Link className="btn" href="/hesap">
            <Icon name="back" />
            {t("common.back")}
          </Link>
        </>
      }
    >
      <ProblemAlert error={account.error ?? transactions.error ?? mine.error} />
      {!mine.loading && !mine.shiftId && policy.can(SCREEN_BUYIN, "record") ? <p className="notice">{t("common.noShift")}</p> : null}
      <Section title={t("accounts.balances")} flush>
        <DataGrid
          label={t("accounts.balances")}
          rows={account.data?.balances}
          loading={account.loading}
          density="compact"
          rowKey={(b) => `${b.instrument}-${b.currency}`}
          columns={[
            { key: "instrument", header: t("money.instrument"), cell: (b) => t(`instrument.${b.instrument as "Cash"}`) },
            { key: "currency", header: t("common.currency"), cell: (b) => b.currency },
            { key: "amount", header: t("common.amount"), align: "end", cell: (b) => <Amount value={b.amount} signed /> },
          ]}
        />
      </Section>
      <Section title={t("accounts.transactions")} aside={transactions.items ? t("common.records", { count: transactions.items.length }) : null} flush>
        <div className="grid-filter">
          <SelectField label={t("common.kind")} value={kind} onChange={(e) => setKind(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {ACCOUNT_TRANSACTION_KINDS.map((k) => (
              <option key={k} value={k}>
                {t(`kind.${k}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<AccountTransaction>
          label={t("accounts.transactions")}
          rows={transactions.items}
          loading={transactions.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "at", header: t("common.requestedAt"), cell: (x) => formatDateTime(locale, x.requestedAt) },
            { key: "kind", header: t("common.kind"), cell: (x) => <KindLabel kind={x.kind} /> },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            { key: "instrument", header: t("money.instrument"), cell: (x) => t(`instrument.${x.instrument as "Cash"}`) },
            { key: "currency", header: t("common.currency"), cell: (x) => x.currency },
            { key: "amount", header: t("common.amount"), align: "end", cell: (x) => <Amount value={x.amount} signed /> },
            { key: "table", header: t("accounts.table"), cell: (x) => x.tableCode ?? "—" },
            { key: "note", header: t("common.note"), className: "wrap", cell: (x) => x.note ?? "—" },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.decision")}</span>,
              className: "actions",
              cell: (x) => {
                const screen = decisionScreenFor(x.kind);
                return x.status === "Pending" && screen && policy.can(screen, "approve") ? (
                  <Button size="small" onClick={() => setDialog({ decide: x })}>{t("common.decide")}</Button>
                ) : null;
              },
            },
          ]}
        />
        <LoadMore show={transactions.hasMore} pending={transactions.loadingMore} onClick={() => void transactions.loadMore()} />
      </Section>
      <OperationDialog open={dialog !== null} title={dialogTitle(dialog, t)} onClose={close}>
        {dialog === "buyIn" || dialog === "cashOut" ? (
          <CageForm mode={dialog} playerId={playerId} defaultShiftId={mine.shiftId ?? ""} onCancel={close} onDone={done} />
        ) : null}
        {dialog === "plaque" ? <PlaqueForm playerId={playerId} onCancel={close} onDone={done} /> : null}
        {dialog === "discount" ? <DiscountForm playerId={playerId} onCancel={close} onDone={done} /> : null}
        {dialog !== null && typeof dialog === "object" ? (
          <DecisionForm
            onCancel={close}
            onDone={done}
            decide={(approve, reasonCode) => (api) => createPlayerAccountsService(api).decide(dialog.decide.kind, dialog.decide.id, approve, reasonCode)}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function AccountPage({ playerId }: { playerId: string }) {
  return (
    <ScreenGuard screen={SCREEN_ACCOUNT}>
      <AccountContent playerId={playerId} />
    </ScreenGuard>
  );
}
