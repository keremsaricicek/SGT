"use client";

import { useState } from "react";
import { ScreenGuard } from "@/shared/access/AccessProvider";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createAccountingService } from "../api/accountingService";
import { StatementGrid } from "./BalanceSheetPage";
import { PeriodFilter, defaultPeriod, validRange } from "./reportParts";
import { SCREEN_INCOME_STATEMENT } from "./screens";

function IncomeStatementContent() {
  const { t } = useI18n();
  const initial = defaultPeriod();
  const [from, setFrom] = useState(initial.from);
  const [to, setTo] = useState(initial.to);
  const ok = validRange(from, to);
  const query = useApiQuery(ok ? `accounting/income-statement?${from}&${to}` : null, (api) => createAccountingService(api).incomeStatement(from, to));
  const report = query.data;
  return (
    <Page title={t("acc.income.title")} actions={<Button icon="refresh" onClick={query.reload} disabled={!ok}>{t("common.refresh")}</Button>}>
      <ProblemAlert error={query.error} />
      {!ok ? <p className="field-error">{t("acc.invalidRange")}</p> : null}
      <Section flush>
        <div className="grid-filter">
          <PeriodFilter from={from} to={to} onFrom={setFrom} onTo={setTo} />
        </div>
      </Section>
      <div className="columns">
        <StatementGrid label={t("acc.income.income")} rows={report?.income} loading={query.loading} />
        <StatementGrid label={t("acc.income.expense")} rows={report?.expense} loading={query.loading} />
      </div>
      <Section title={t("acc.totalsByCurrency")} flush>
        <DataGrid
          label={t("acc.totalsByCurrency")}
          rows={report?.totals}
          loading={query.loading}
          rowKey={(x) => x.currency}
          columns={[
            { key: "currency", header: t("common.currency"), cell: (x) => x.currency },
            { key: "income", header: t("acc.income.income"), align: "end", cell: (x) => <Amount value={x.income} /> },
            { key: "expense", header: t("acc.income.expense"), align: "end", cell: (x) => <Amount value={x.expense} /> },
            { key: "net", header: t("acc.income.net"), align: "end", cell: (x) => <Amount value={x.net} signed /> },
            { key: "netTry", header: t("acc.income.netTry"), align: "end", cell: (x) => <Amount value={x.netTry} signed /> },
          ]}
        />
      </Section>
    </Page>
  );
}

export function IncomeStatementPage() {
  return (
    <ScreenGuard screen={SCREEN_INCOME_STATEMENT}>
      <IncomeStatementContent />
    </ScreenGuard>
  );
}
