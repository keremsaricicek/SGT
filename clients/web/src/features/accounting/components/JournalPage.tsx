"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { CURRENCIES, newRequestId } from "@/shared/format/decimal";
import { formatDate, formatDateTime, todayLocal } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createAccountingService, journalBalance } from "../api/accountingService";
import type { Account, JournalLineInput, JournalSummary } from "../api/types";
import { useAccountOptions, useJournal, useJournals } from "../hooks/useAccounting";
import { AccountSelect } from "./AccountSelect";
import { SCREEN_JOURNAL, SCREEN_REVERSAL } from "./screens";

interface FormLine {
  readonly key: string;
  readonly accountCode: string;
  readonly side: string;
  readonly currency: string;
  readonly amount: string;
  readonly memo: string;
}

const blankLine = (side: string): FormLine => ({ key: newRequestId(), accountCode: "", side, currency: "TRY", amount: "", memo: "" });

/** Satırları API biçimine çevirir; hesap seçili ve tutar pozitif olmalı, en az iki satır ve her para biriminde borç = alacak. */
export function toJournalLines(lines: readonly FormLine[]): JournalLineInput[] | null {
  if (lines.length < 2 || lines.some((l) => !l.accountCode)) return null;
  const normalized = lines.map((l) => ({ ...l, amount: l.amount.trim().replace(",", ".") }));
  const balance = journalBalance(normalized);
  if (!balance || !balance.every((b) => b.balanced)) return null;
  return normalized.map((l) => ({ accountCode: l.accountCode, currency: l.currency, side: l.side, amount: l.amount, memo: l.memo.trim() || null }));
}

function PostForm({ accounts, loading, onCancel, onDone }: { accounts: readonly Account[]; loading: boolean; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [entryDate, setEntryDate] = useState(todayLocal());
  const [description, setDescription] = useState("");
  const [lines, setLines] = useState<FormLine[]>(() => [blankLine("Debit"), blankLine("Credit")]);
  const journalId = useRequestId(JSON.stringify([entryDate, description, lines]));
  const patch = (key: string, change: Partial<FormLine>) => setLines((ls) => ls.map((l) => (l.key === key ? { ...l, ...change } : l)));
  const balance = journalBalance(lines.map((l) => ({ ...l, amount: l.amount.trim().replace(",", ".") })));
  return (
    <OperationForm
      submitLabel={t("acc.journal.post")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const built = toJournalLines(lines);
        if (!built || !entryDate || !description.trim()) return null;
        return (api) => createAccountingService(api).postJournal({ journalId, entryDate, description: description.trim(), lines: built, reasonCode });
      }}
    >
      <TextField label={t("common.date")} type="date" value={entryDate} onChange={(e) => setEntryDate(e.target.value)} required />
      <TextField label={t("common.description")} value={description} onChange={(e) => setDescription(e.target.value)} required />
      {lines.map((line, index) => (
        <fieldset key={line.key} className="subform span-all">
          <legend>{t("acc.journal.line", { n: index + 1 })}</legend>
          <div className="form-grid">
            <AccountSelect label={t("acc.account")} value={line.accountCode} onChange={(accountCode) => patch(line.key, { accountCode })} accounts={accounts} loading={loading} required />
            <SelectField label={t("acc.journal.side")} value={line.side} onChange={(e) => patch(line.key, { side: e.target.value })} required>
              <option value="Debit">{t("acc.debit")}</option>
              <option value="Credit">{t("acc.credit")}</option>
            </SelectField>
            <SelectField label={t("common.currency")} value={line.currency} onChange={(e) => patch(line.key, { currency: e.target.value })} required>
              {CURRENCIES.map((c) => (
                <option key={c}>{c}</option>
              ))}
            </SelectField>
            <TextField label={t("common.amount")} inputMode="decimal" autoComplete="off" value={line.amount} onChange={(e) => patch(line.key, { amount: e.target.value })} required />
            <TextField label={t("acc.journal.memo")} value={line.memo} onChange={(e) => patch(line.key, { memo: e.target.value })} className="span-all" />
          </div>
          {lines.length > 2 ? <Button size="small" onClick={() => setLines((ls) => ls.filter((l) => l.key !== line.key))}>{t("common.removeLine")}</Button> : null}
        </fieldset>
      ))}
      <div className="span-all">
        <Button size="small" icon="add" onClick={() => setLines((ls) => [...ls, blankLine("Debit")])}>{t("common.addLine")}</Button>
      </div>
      <p className="span-all" role="status">
        {balance === null
          ? t("acc.journal.balanceUnknown")
          : balance.map((b) => (
              <Badge key={b.currency} tone={b.balanced ? "success" : "danger"}>
                {b.currency}: {b.debit} / {b.credit} {b.balanced ? t("acc.balanced") : t("acc.unbalanced")}
              </Badge>
            ))}
      </p>
    </OperationForm>
  );
}

function JournalDetail({ journalId, accounts }: { journalId: string; accounts: readonly Account[] }) {
  const { t, locale } = useI18n();
  const query = useJournal(journalId);
  const journal = query.data;
  const name = (code: string) => accounts.find((a) => a.code === code)?.name ?? "";
  return (
    <>
      <ProblemAlert error={query.error} />
      {journal ? (
        <p>
          #{journal.number} · {formatDate(locale, journal.entryDate)} · {journal.description}
        </p>
      ) : null}
      <DataGrid
        label={t("acc.journal.lines")}
        rows={journal?.lines}
        loading={query.loading}
        density="compact"
        rowKey={(l) => `${l.accountCode}-${l.currency}-${l.debit}-${l.credit}-${l.memo ?? ""}`}
        columns={[
          { key: "account", header: t("acc.account"), cell: (l) => `${l.accountCode} ${name(l.accountCode)}` },
          { key: "debit", header: t("acc.debit"), align: "end", cell: (l) => (Number(l.debit) ? <Amount value={l.debit} /> : "") },
          { key: "credit", header: t("acc.credit"), align: "end", cell: (l) => (Number(l.credit) ? <Amount value={l.credit} /> : "") },
          { key: "currency", header: t("common.currency"), cell: (l) => l.currency },
          { key: "rate", header: t("acc.rate"), align: "end", cell: (l) => <Amount value={l.rateTry} /> },
          { key: "try", header: t("acc.tryAmount"), align: "end", cell: (l) => <Amount value={l.tryAmount} /> },
          { key: "memo", header: t("acc.journal.memo"), className: "wrap", cell: (l) => l.memo ?? "" },
        ]}
      />
      {journal ? <p className="muted">{t("acc.journal.postedAt", { at: formatDateTime(locale, journal.postedAt) })}</p> : null}
    </>
  );
}

function ReversalForm({ journal, onCancel, onDone }: { journal: JournalSummary; onCancel: () => void; onDone: () => void }) {
  const { t, locale } = useI18n();
  const [entryDate, setEntryDate] = useState(todayLocal());
  const requestId = useRequestId(JSON.stringify([journal.id, entryDate]));
  return (
    <OperationForm
      submitLabel={t("acc.journal.requestReversal")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (entryDate ? (api) => createAccountingService(api).requestReversal(journal.id, { requestId, entryDate, reasonCode }) : null)}
    >
      <p className="span-all">
        #{journal.number} · {formatDate(locale, journal.entryDate)} · {journal.description}
      </p>
      <p className="info-note span-all">{t("acc.journal.reversalHint")}</p>
      <TextField label={t("acc.journal.reversalDate")} type="date" value={entryDate} onChange={(e) => setEntryDate(e.target.value)} required />
    </OperationForm>
  );
}

type Active = { readonly mode: "post" } | { readonly mode: "detail" | "reverse"; readonly journal: JournalSummary } | null;

function JournalContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const accounts = useAccountOptions();
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [accountCode, setAccountCode] = useState("");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<Active>(null);
  const list = useJournals(from, to, accountCode, token);
  const close = () => setActive(null);
  const done = () => {
    close();
    setToken((n) => n + 1);
  };
  const title = active?.mode === "post" ? t("acc.journal.post") : active?.mode === "reverse" ? t("acc.journal.requestReversal") : t("acc.journal.lines");
  return (
    <Page
      title={t("acc.journal.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_JOURNAL} action="post">
            <Button icon="add" onClick={() => setActive({ mode: "post" })}>{t("acc.journal.post")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? accounts.error} />
      <Section flush>
        <div className="grid-filter">
          <TextField label={t("common.from")} type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
          <TextField label={t("common.to")} type="date" value={to} onChange={(e) => setTo(e.target.value)} />
          <AccountSelect label={t("acc.account")} value={accountCode} onChange={setAccountCode} accounts={accounts.data ?? []} loading={accounts.loading} emptyLabel={t("common.all")} />
        </div>
        <DataGrid<JournalSummary>
          label={t("acc.journal.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(j) => j.id}
          columns={[
            { key: "number", header: t("acc.journal.number"), align: "end", cell: (j) => j.number },
            { key: "date", header: t("common.date"), cell: (j) => formatDate(locale, j.entryDate) },
            { key: "description", header: t("common.description"), className: "wrap", cell: (j) => j.description },
            { key: "source", header: t("acc.journal.source"), cell: (j) => t(`acc.source.${j.source as "Manual"}`) },
            { key: "sourceKey", header: t("acc.mapping.sourceKey"), cell: (j) => (j.sourceKey ? <code>{j.sourceKey}</code> : "—") },
            { key: "postedAt", header: t("acc.journal.postedLabel"), cell: (j) => formatDateTime(locale, j.postedAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (j) => (
                <>
                  <Button size="small" onClick={() => setActive({ mode: "detail", journal: j })}>{t("common.details")}</Button>
                  {policy.can(SCREEN_REVERSAL, "request") && j.source !== "Reversal" && !j.reversesJournalId ? (
                    <Button size="small" onClick={() => setActive({ mode: "reverse", journal: j })}>{t("acc.journal.requestReversal")}</Button>
                  ) : null}
                </>
              ),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={title} onClose={close}>
        {active?.mode === "post" ? <PostForm accounts={accounts.data ?? []} loading={accounts.loading} onCancel={close} onDone={done} /> : null}
        {active?.mode === "detail" ? <JournalDetail journalId={active.journal.id} accounts={accounts.data ?? []} /> : null}
        {active?.mode === "reverse" ? <ReversalForm journal={active.journal} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function JournalPage() {
  return (
    <ScreenGuard screen={SCREEN_JOURNAL}>
      <JournalContent />
    </ScreenGuard>
  );
}
