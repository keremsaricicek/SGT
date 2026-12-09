"use client";

import { useState } from "react";
import { ScreenGuard } from "@/shared/access/AccessProvider";
import { todayLocal } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createAccountingService } from "../api/accountingService";
import type { BalanceSheet } from "../api/types";
import { BalanceBadge, Figure } from "./reportParts";
import { SCREEN_BALANCE_SHEET } from "./screens";

type Line = BalanceSheet["assets"][number];

export function StatementGrid({ label, rows, loading }: { label: string; rows: readonly Line[] | undefined; loading: boolean }) {
  const { t } = useI18n();
  return (
    <Section title={label} flush>
      <DataGrid<Line>
        label={label}
        rows={rows}
        loading={loading}
        density="compact"
        rowKey={(l) => `${l.accountCode}-${l.currency}`}
        columns={[
          { key: "code", header: t("common.code"), cell: (l) => <code>{l.accountCode}</code> },
          { key: "name", header: t("common.name"), cell: (l) => l.accountName },
          { key: "currency", header: t("common.currency"), cell: (l) => l.currency },
          { key: "amount", header: t("common.amount"), align: "end", cell: (l) => <Amount value={l.amount} /> },
          { key: "try", header: t("acc.tryAmount"), align: "end", cell: (l) => <Amount value={l.tryAmount} /> },
        ]}
      />
    </Section>
  );
}

function BalanceSheetContent() {
  const { t } = useI18n();
  const [asOf, setAsOf] = useState(todayLocal());
  const query = useApiQuery(asOf ? `accounting/balance-sheet?${asOf}` : null, (api) => createAccountingService(api).balanceSheet(asOf));
  const report = query.data;
  return (
    <Page
      title={t("acc.balance.title")}
      meta={report ? <BalanceBadge balanced={report.isBalancedTry} /> : null}
      actions={<Button icon="refresh" onClick={query.reload} disabled={!asOf}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={query.error} />
      <Section flush>
        <div className="grid-filter">
          <TextField label={t("acc.balance.asOf")} type="date" value={asOf} onChange={(e) => setAsOf(e.target.value)} required />
        </div>
        {report ? (
          <div className="figures" role="group" aria-label={t("acc.balance.tryIndicator")}>
            <Figure label={`${t("acc.balance.assets")} (TRY)`}><Amount value={report.assetsTry} /></Figure>
            <Figure label={`${t("acc.balance.liabilitiesEquity")} (TRY)`}><Amount value={report.liabilitiesAndEquityTry} /></Figure>
            <Figure label={`${t("acc.balance.netResult")} (TRY)`}><Amount value={report.netResultTry} signed /></Figure>
            <Figure label={t("acc.balanceState")}><BalanceBadge balanced={report.isBalancedTry} /></Figure>
          </div>
        ) : null}
      </Section>
      <div className="columns">
        <StatementGrid label={t("acc.balance.assets")} rows={report?.assets} loading={query.loading} />
        <StatementGrid label={t("acc.balance.liabilities")} rows={report?.liabilities} loading={query.loading} />
        <StatementGrid label={t("acc.balance.equity")} rows={report?.equity} loading={query.loading} />
      </div>
      <Section title={t("acc.totalsByCurrency")} flush>
        <DataGrid
          label={t("acc.totalsByCurrency")}
          rows={report?.totals}
          loading={query.loading}
          rowKey={(x) => x.currency}
          columns={[
            { key: "currency", header: t("common.currency"), cell: (x) => x.currency },
            { key: "assets", header: t("acc.balance.assets"), align: "end", cell: (x) => <Amount value={x.assets} /> },
            { key: "le", header: t("acc.balance.liabilitiesEquity"), align: "end", cell: (x) => <Amount value={x.liabilitiesAndEquity} /> },
            { key: "net", header: t("acc.balance.netResult"), align: "end", cell: (x) => <Amount value={x.netResult} signed /> },
            { key: "state", header: t("acc.balanceState"), cell: (x) => <BalanceBadge balanced={x.isBalanced} /> },
          ]}
        />
      </Section>
    </Page>
  );
}

export function BalanceSheetPage() {
  return (
    <ScreenGuard screen={SCREEN_BALANCE_SHEET}>
      <BalanceSheetContent />
    </ScreenGuard>
  );
}
