"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { Tabs } from "@/shared/ui/Tabs";
import { createAccountingService } from "../api/accountingService";
import type { Account, Mapping, MappingProposal, SourceKey } from "../api/types";
import { DECISION_STATUSES } from "../api/types";
import { useAccountOptions, useMappings, useProposals, useSourceKeys } from "../hooks/useAccounting";
import { AccountSelect } from "./AccountSelect";
import { SCREEN_MAPPING } from "./screens";
import { DefaultMappingActions } from "./DefaultMappingActions";

/** Vergi oranı boşsa vergisiz eşleme (null); doluysa 0–100 arası sayı. Geçersizse undefined. */
export function parseOptionalRate(value: string): string | null | undefined {
  const normalized = value.trim().replace(",", ".");
  if (!normalized) return null;
  if (!/^\d+(\.\d+)?$/.test(normalized) || Number(normalized) > 100) return undefined;
  return normalized;
}

function ProposeForm({ sourceKeys, accounts, loading, onCancel, onDone }: { sourceKeys: readonly SourceKey[]; accounts: readonly Account[]; loading: boolean; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [sourceKey, setSourceKey] = useState("");
  const [debit, setDebit] = useState("");
  const [credit, setCredit] = useState("");
  const [rate, setRate] = useState("");
  const [taxAccount, setTaxAccount] = useState("");
  const requestId = useRequestId(JSON.stringify([sourceKey, debit, credit, rate, taxAccount]));
  const selected = sourceKeys.find((k) => k.key === sourceKey);
  return (
    <OperationForm
      submitLabel={t("acc.mapping.propose")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const taxRate = parseOptionalRate(rate);
        if (!sourceKey || !debit || !credit || taxRate === undefined) return null;
        if ((taxRate !== null) !== Boolean(taxAccount)) return null;
        return (api) =>
          createAccountingService(api).proposeMapping({ requestId, sourceKey, debitAccount: debit, creditAccount: credit, taxRatePercent: taxRate, taxAccount: taxAccount || null, reasonCode });
      }}
    >
      <SelectField label={t("acc.mapping.sourceKey")} value={sourceKey} onChange={(e) => setSourceKey(e.target.value)} required className="span-all">
        <option value="">—</option>
        {sourceKeys.map((k) => (
          <option key={k.key} value={k.key}>
            {k.key}
          </option>
        ))}
      </SelectField>
      {selected ? <p className="info-note span-all">{selected.description}</p> : null}
      <AccountSelect label={t("acc.mapping.debit")} value={debit} onChange={setDebit} accounts={accounts} loading={loading} required />
      <AccountSelect label={t("acc.mapping.credit")} value={credit} onChange={setCredit} accounts={accounts} loading={loading} required />
      <TextField label={t("acc.mapping.taxRate")} inputMode="decimal" autoComplete="off" value={rate} onChange={(e) => setRate(e.target.value)} />
      <AccountSelect label={t("acc.mapping.taxAccount")} value={taxAccount} onChange={setTaxAccount} accounts={accounts} loading={loading} />
      <p className="info-note span-all">{t("acc.mapping.taxHint")}</p>
    </OperationForm>
  );
}

function MappingCells(t: ReturnType<typeof useI18n>["t"]) {
  return [
    { key: "sourceKey", header: t("acc.mapping.sourceKey"), cell: (m: Mapping) => <code>{m.sourceKey}</code> },
    { key: "debit", header: t("acc.mapping.debit"), cell: (m: Mapping) => m.debitAccount },
    { key: "credit", header: t("acc.mapping.credit"), cell: (m: Mapping) => m.creditAccount },
    { key: "rate", header: t("acc.mapping.taxRate"), align: "end" as const, cell: (m: Mapping) => (m.taxRatePercent === null ? "—" : `% ${m.taxRatePercent}`) },
    { key: "taxAccount", header: t("acc.mapping.taxAccount"), cell: (m: Mapping) => m.taxAccount ?? "—" },
  ];
}

type Active = { readonly mode: "propose" } | { readonly mode: "decide"; readonly proposal: MappingProposal } | null;

function MappingsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const accounts = useAccountOptions();
  const sourceKeys = useSourceKeys();
  const mappings = useMappings();
  const [status, setStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const proposals = useProposals(status, token);
  const [active, setActive] = useState<Active>(null);
  const close = () => setActive(null);
  const done = () => {
    close();
    setToken((n) => n + 1);
    mappings.reload();
  };
  const cells = MappingCells(t);
  const approvedKeys = new Set((mappings.data ?? []).map((m) => m.sourceKey));
  const unmapped = (sourceKeys.data ?? []).filter((k) => !approvedKeys.has(k.key));
  return (
    <Page
      title={t("acc.mapping.title")}
      actions={
        <>
          <Can screen={SCREEN_MAPPING} action="propose">
            <Button icon="add" onClick={() => setActive({ mode: "propose" })}>{t("acc.mapping.propose")}</Button>
          </Can>
          <DefaultMappingActions onDone={() => setToken((n) => n + 1)} />
          <Button
            icon="refresh"
            onClick={() => {
              mappings.reload();
              setToken((n) => n + 1);
            }}
          >
            {t("common.refresh")}
          </Button>
        </>
      }
    >
      <ProblemAlert error={mappings.error ?? proposals.error ?? accounts.error ?? sourceKeys.error} />
      {unmapped.length > 0 ? <p className="notice">{t("acc.mapping.unmapped", { keys: unmapped.map((k) => k.key).join(", ") })}</p> : null}
      <Tabs
        label={t("acc.mapping.title")}
        tabs={[
          {
            id: "active",
            label: t("acc.mapping.active"),
            count: mappings.data?.length,
            flush: true,
            content: <DataGrid<Mapping> label={t("acc.mapping.active")} rows={mappings.data} loading={mappings.loading} rowKey={(m) => m.sourceKey} columns={cells} />,
          },
          {
            id: "proposals",
            label: t("acc.mapping.proposals"),
            flush: true,
            content: (
              <Section flush>
                <div className="grid-filter">
                  <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
                    <option value="">{t("common.all")}</option>
                    {DECISION_STATUSES.map((s) => (
                      <option key={s} value={s}>
                        {t(`status.${s}`)}
                      </option>
                    ))}
                  </SelectField>
                </div>
                <DataGrid<MappingProposal>
                  label={t("acc.mapping.proposals")}
                  rows={proposals.items}
                  loading={proposals.loading}
                  rowKey={(p) => p.id}
                  columns={[
                    ...cells.map((c) => ({ ...c, cell: (p: MappingProposal) => c.cell(p.mapping) })),
                    { key: "status", header: t("common.status"), cell: (p) => <StatusBadge status={p.status} /> },
                    { key: "requestedAt", header: t("common.requestedAt"), cell: (p) => formatDateTime(locale, p.requestedAt) },
                    {
                      key: "actions",
                      header: <span className="visually-hidden">{t("common.operations")}</span>,
                      className: "actions",
                      cell: (p) => (p.status === "Pending" && policy.can(SCREEN_MAPPING, "approve") ? <Button size="small" onClick={() => setActive({ mode: "decide", proposal: p })}>{t("common.decide")}</Button> : null),
                    },
                  ]}
                />
                <LoadMore show={proposals.hasMore} pending={proposals.loadingMore} onClick={() => void proposals.loadMore()} />
              </Section>
            ),
          },
        ]}
      />
      <OperationDialog open={active !== null} title={active?.mode === "propose" ? t("acc.mapping.propose") : t("common.decision")} onClose={close}>
        {active?.mode === "propose" ? <ProposeForm sourceKeys={sourceKeys.data ?? []} accounts={accounts.data ?? []} loading={accounts.loading} onCancel={close} onDone={done} /> : null}
        {active?.mode === "decide" ? (
          <DecisionForm onCancel={close} onDone={done} decide={(approve, reasonCode) => (api) => createAccountingService(api).decideMapping(active.proposal.id, approve, reasonCode)}>
            <p className="span-all">
              <code>{active.proposal.mapping.sourceKey}</code>: {active.proposal.mapping.debitAccount} / {active.proposal.mapping.creditAccount}
            </p>
          </DecisionForm>
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function MappingsPage() {
  return (
    <ScreenGuard screen={SCREEN_MAPPING}>
      <MappingsContent />
    </ScreenGuard>
  );
}
