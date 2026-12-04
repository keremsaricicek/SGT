"use client";

import { useState } from "react";
import { ScreenGuard } from "@/shared/access/AccessProvider";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createAccountingService } from "../api/accountingService";
import type { TrialBalance } from "../api/types";
import { BalanceBadge, Figure, PeriodFilter, defaultPeriod, validRange } from "./reportParts";
import { SCREEN_TRIAL_BALANCE } from "./screens";

type Line = TrialBalance["lines"][number];

function TrialBalanceContent() {
  const { t } = useI18n();
  const initial = defaultPeriod();
  const [from, setFrom] = useState(initial.from);
  const [to, setTo] = useState(initial.to);
  const [view, setView] = useState<"native" | "try">("native");
  const ok = validRange(from, to);
  const query = useApiQuery(ok ? `accounting/trial-balance?${from}&${to}` : null, (api) => createAccountingService(api).trialBalance(from, to));
  const report = query.data;
  const inTry = view === "try";
  return (
    <Page
      title={t("acc.trial.title")}
      meta={report ? <BalanceBadge balanced={report.tryTotal.isBalanced} /> : null}
      actions={<Button icon="refresh" onClick={query.reload} disabled={!ok}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={query.error} />
      {!ok ? <p className="field-error">{t("acc.invalidRange")}</p> : null}
      <Section flush>
        <div className="grid-filter">
          <PeriodFilter from={from} to={to} onFrom={setFrom} onTo={setTo} />
          <SelectField label={t("acc.view")} value={view} onChange={(e) => setView(e.target.value as "native" | "try")}>
            <option value="native">{t("acc.view.native")}</option>
            <option value="try">{t("acc.view.try")}</option>
          </SelectField>
        </div>
        {report ? (
          <div className="figures">
            <Figure label={`${t("acc.debit")} (TRY)`}><Amount value={report.tryTotal.debit} /></Figure>
            <Figure label={`${t("acc.credit")} (TRY)`}><Amount value={report.tryTotal.credit} /></Figure>
            <Figure label={t("acc.balanceState")}><BalanceBadge balanced={report.tryTotal.isBalanced} /></Figure>
          </div>
        ) : null}
        <DataGrid<Line>
          label={t("acc.trial.title")}
          rows={report?.lines}
          loading={query.loading}
          density="compact"
          rowKey={(l) => `${l.accountCode}-${l.currency}`}
          columns={[
            { key: "code", header: t("common.code"), cell: (l) => <code>{l.accountCode}</code> },
            { key: "name", header: t("common.name"), cell: (l) => l.accountName },
            { key: "kind", header: t("common.kind"), cell: (l) => t(`acc.kind.${l.kind as "Asset"}`) },
            { key: "currency", header: t("common.currency"), cell: (l) => (inTry ? "TRY" : l.currency) },
            { key: "opening", header: t("acc.trial.opening"), align: "end", cell: (l) => <Amount value={inTry ? l.openingTry : l.opening} signed /> },
            { key: "debit", header: t("acc.debit"), align: "end", cell: (l) => <Amount value={inTry ? l.debitTry : l.debit} /> },
            { key: "credit", header: t("acc.credit"), align: "end", cell: (l) => <Amount value={inTry ? l.creditTry : l.credit} /> },
            { key: "closing", header: t("acc.trial.closing"), align: "end", cell: (l) => <Amount value={inTry ? l.closingTry : l.closing} signed /> },
          ]}
        />
      </Section>
      <Section title={t("acc.totalsByCurrency")} flush>
        <DataGrid
          label={t("acc.totalsByCurrency")}
          rows={report?.totals}
          loading={query.loading}
          rowKey={(x) => x.currency}
          columns={[
            { key: "currency", header: t("common.currency"), cell: (x) => x.currency },
            { key: "debit", header: t("acc.debit"), align: "end", cell: (x) => <Amount value={x.debit} /> },
            { key: "credit", header: t("acc.credit"), align: "end", cell: (x) => <Amount value={x.credit} /> },
            { key: "state", header: t("acc.balanceState"), cell: (x) => <BalanceBadge balanced={x.isBalanced} /> },
          ]}
        />
      </Section>
    </Page>
  );
}

export function TrialBalancePage() {
  return (
    <ScreenGuard screen={SCREEN_TRIAL_BALANCE}>
      <TrialBalanceContent />
    </ScreenGuard>
  );
}
