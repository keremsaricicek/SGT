"use client";

import { useState } from "react";
import type { FormEvent } from "react";
import { ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime, formatInteger, localInputToIso } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { ReconciliationLine } from "../api/playerAccountsService";
import { useReconciliation } from "../hooks/usePlayerAccounts";
import { SCREEN_RECONCILIATION } from "./screens";

function ReconciliationContent() {
  const { t, locale } = useI18n();
  const [form, setForm] = useState({ from: "", to: "" });
  const [range, setRange] = useState<{ from: string | null; to: string | null }>({ from: null, to: null });
  const [token, setToken] = useState(0);
  const report = useReconciliation(range.from, range.to, token);
  const data = report.data;
  const submit = (event: FormEvent) => {
    event.preventDefault();
    setRange({ from: localInputToIso(form.from), to: localInputToIso(form.to) });
    setToken((n) => n + 1);
  };
  const instrument = (name: string) => t(`instrument.${name as "Cash"}`);

  return (
    <Page
      title={t("accounts.reconciliation")}
      meta={data ? <><Badge tone={data.balanced ? "success" : "danger"}>{data.balanced ? t("accounts.balanced") : t("accounts.unbalanced")}</Badge> {formatDateTime(locale, data.from)} – {formatDateTime(locale, data.to)}</> : null}
    >
      <Section>
        <form className="form-grid" onSubmit={submit}>
          <TextField label={t("common.from")} type="datetime-local" value={form.from} onChange={(e) => setForm((f) => ({ ...f, from: e.target.value }))} />
          <TextField label={t("common.to")} type="datetime-local" value={form.to} onChange={(e) => setForm((f) => ({ ...f, to: e.target.value }))} />
          <div>
            <Button type="submit" variant="primary" icon="filter">{t("common.filter")}</Button>
          </div>
        </form>
      </Section>
      <ProblemAlert error={report.error} />
      <Section title={t("accounts.holders")} flush>
        <DataGrid<ReconciliationLine>
          label={t("accounts.holders")}
          rows={data?.lines}
          loading={report.loading}
          rowKey={(l) => `${l.instrument}-${l.currency}`}
          columns={[
            { key: "instrument", header: t("money.instrument"), cell: (l) => instrument(l.instrument) },
            { key: "currency", header: t("common.currency"), cell: (l) => l.currency },
            { key: "player", header: t("accounts.holder.player"), align: "end", cell: (l) => <Amount value={l.player} signed /> },
            { key: "drawer", header: t("accounts.holder.drawer"), align: "end", cell: (l) => <Amount value={l.drawer} signed /> },
            { key: "table", header: t("accounts.holder.table"), align: "end", cell: (l) => <Amount value={l.table} signed /> },
            { key: "outside", header: t("accounts.holder.outside"), align: "end", cell: (l) => <Amount value={l.outside} signed /> },
            { key: "house", header: t("accounts.holder.house"), align: "end", cell: (l) => <Amount value={l.house} signed /> },
            { key: "diff", header: t("vault.difference"), align: "end", cell: (l) => <Amount value={l.difference ?? 0} signed /> },
          ]}
        />
      </Section>
      <div className="columns">
        <Section title={t("accounts.balances")} flush>
          <DataGrid
            label={t("accounts.balances")}
            rows={data?.playerBalances}
            loading={report.loading}
            density="compact"
            rowKey={(b) => `${b.instrument}-${b.currency}`}
            columns={[
              { key: "instrument", header: t("money.instrument"), cell: (b) => instrument(b.instrument) },
              { key: "currency", header: t("common.currency"), cell: (b) => b.currency },
              { key: "amount", header: t("common.amount"), align: "end", cell: (b) => <Amount value={b.amount} signed /> },
            ]}
          />
        </Section>
        {data?.unappliedHands && data.unappliedHands.length > 0 ? (
          <Section title={t("accounts.unapplied")} flush>
            <DataGrid
              label={t("accounts.unapplied")}
              rows={data.unappliedHands}
              density="compact"
              rowKey={(l) => l.currency}
              columns={[
                { key: "currency", header: t("common.currency"), cell: (l) => l.currency },
                { key: "count", header: t("accounts.count"), align: "end", cell: (l) => formatInteger(locale, l.count) },
                { key: "delta", header: t("accounts.chipDelta"), align: "end", cell: (l) => <Amount value={l.chipDelta} signed /> },
              ]}
            />
          </Section>
        ) : null}
      </div>
    </Page>
  );
}

export function ReconciliationPage() {
  return (
    <ScreenGuard screen={SCREEN_RECONCILIATION}>
      <ReconciliationContent />
    </ScreenGuard>
  );
}
