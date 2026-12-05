"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { newRequestId, parsePositiveAmount } from "@/shared/format/decimal";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PlayerLookupField } from "@/shared/lookup/PlayerLookupField";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { AmountField, CurrencyField } from "@/shared/ui/MoneyFields";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { CompPolicy, DirectComp } from "../api/loyaltyService";
import { COMP_KINDS, COMP_STATUSES, createLoyaltyService } from "../api/loyaltyService";
import { useCompPolicy, useDirectComps } from "../hooks/useLoyalty";
import { ProposalDecisionForm } from "./ProposalDecisionForm";

const SCREEN = "loyalty.comp";

function GiveForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [playerId, setPlayerId] = useState("");
  const [kind, setKind] = useState<string>(COMP_KINDS[0]);
  const [currency, setCurrency] = useState("TRY");
  const [amount, setAmount] = useState("");
  const [text, setText] = useState("");
  const compId = useRequestId(JSON.stringify([playerId, kind, currency, amount, text]));
  return (
    <OperationForm
      submitLabel={t("comps.give")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        if (!value || !playerId || !text.trim()) return null;
        return (api) => createLoyaltyService(api).giveComp({ compId, playerId, kind, currency, amount: value, text: text.trim(), reasonCode });
      }}
    >
      <PlayerLookupField value={playerId} onChange={setPlayerId} />
      <SelectField label={t("common.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {COMP_KINDS.map((k) => (
          <option key={k} value={k}>
            {t(`comps.kind.${k}`)}
          </option>
        ))}
      </SelectField>
      <CurrencyField value={currency} onChange={setCurrency} />
      <AmountField value={amount} onChange={setAmount} />
      <TextField label={t("comps.description")} value={text} onChange={(e) => setText(e.target.value)} required className="span-all" />
    </OperationForm>
  );
}

function PolicyForm({ current, onCancel, onDone }: { current: CompPolicy; onCancel: () => void; onDone: (proposalId: string) => void }) {
  const { t } = useI18n();
  const [maxPerComp, setMax] = useState(String(current.maxPerComp));
  const [threshold, setThreshold] = useState(String(current.approvalThreshold));
  const [daily, setDaily] = useState(String(current.dailyUserLimit));
  const [proposalId] = useState(newRequestId);
  return (
    <OperationForm
      submitLabel={t("loyalty.propose")}
      onCancel={onCancel}
      onDone={() => onDone(proposalId)}
      build={(reasonCode) => {
        const a = parsePositiveAmount(maxPerComp);
        const b = parsePositiveAmount(threshold);
        const c = parsePositiveAmount(daily);
        if (!a || !b || !c) return null;
        return (api) => createLoyaltyService(api).proposePolicy({ proposalId, maxPerComp: a, approvalThreshold: b, dailyUserLimit: c, reasonCode });
      }}
    >
      <AmountField label={t("comps.policy.maxPerComp")} value={maxPerComp} onChange={setMax} />
      <AmountField label={t("comps.policy.approvalThreshold")} value={threshold} onChange={setThreshold} />
      <AmountField label={t("comps.policy.dailyUserLimit")} value={daily} onChange={setDaily} />
    </OperationForm>
  );
}

type Active = "give" | "policy" | "policyDecision" | { readonly decide: DirectComp } | null;

function CompsContent() {
  const { t, locale } = useI18n();
  const { policy: access } = useAccess();
  const [status, setStatus] = useState("");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<Active>(null);
  const [lastProposal, setLastProposal] = useState("");
  const list = useDirectComps(status, token);
  const policy = useCompPolicy(token);
  const close = () => setActive(null);
  const done = () => {
    close();
    setToken((n) => n + 1);
  };
  const title = active === "give" ? t("comps.give") : active === "policy" ? t("loyalty.propose") : t("common.decision");

  return (
    <Page
      title={t("comps.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={
        <>
          <Can screen={SCREEN} action="give">
            <Button icon="add" onClick={() => setActive("give")}>{t("comps.give")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? policy.error} />
      <Section
        title={t("comps.policy")}
        aside={
          <>
            <Can screen={SCREEN} action="policy_propose">
              <Button size="small" disabled={!policy.data} onClick={() => setActive("policy")}>{t("loyalty.propose")}</Button>
            </Can>{" "}
            <Can screen={SCREEN} action="policy_approve">
              <Button size="small" onClick={() => setActive("policyDecision")}>{t("common.decide")}</Button>
            </Can>
          </>
        }
      >
        {lastProposal ? <p className="info-note">{t("loyalty.proposalCreated")}: <code>{lastProposal}</code></p> : null}
        <dl className="props">
          <div><dt>{t("comps.policy.maxPerComp")}</dt><dd>{policy.data ? <Amount value={policy.data.maxPerComp} /> : "…"}</dd></div>
          <div><dt>{t("comps.policy.approvalThreshold")}</dt><dd>{policy.data ? <Amount value={policy.data.approvalThreshold} /> : "…"}</dd></div>
          <div><dt>{t("comps.policy.dailyUserLimit")}</dt><dd>{policy.data ? <Amount value={policy.data.dailyUserLimit} /> : "…"}</dd></div>
        </dl>
      </Section>
      <Section title={t("comps.direct")} flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {COMP_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<DirectComp>
          label={t("comps.direct")}
          rows={list.items}
          loading={list.loading}
          rowKey={(c) => c.id}
          columns={[
            { key: "at", header: t("common.requestedAt"), cell: (c) => formatDateTime(locale, c.requestedAt) },
            { key: "player", header: t("common.player"), cell: (c) => <code>{c.playerId.slice(0, 8)}</code> },
            { key: "kind", header: t("common.kind"), cell: (c) => t(`comps.kind.${c.kind as "Food"}`) },
            { key: "amount", header: t("common.amount"), align: "end", cell: (c) => <><span className="muted">{c.currency}</span> <Amount value={c.amount} /></> },
            { key: "try", header: t("cashComps.tryAmount"), align: "end", cell: (c) => <Amount value={c.tryAmount} /> },
            { key: "desc", header: t("comps.description"), className: "wrap", cell: (c) => c.description },
            { key: "status", header: t("common.status"), cell: (c) => <StatusBadge status={c.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.decision")}</span>,
              className: "actions",
              cell: (c) =>
                c.status === "Pending" && access.can(SCREEN, "approve") ? (
                  <Button size="small" onClick={() => setActive({ decide: c })}>{t("common.decide")}</Button>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={title} onClose={close}>
        {active === "give" ? <GiveForm onCancel={close} onDone={done} /> : null}
        {active === "policy" && policy.data ? (
          <PolicyForm
            current={policy.data}
            onCancel={close}
            onDone={(id) => {
              setLastProposal(id);
              done();
            }}
          />
        ) : null}
        {active === "policyDecision" ? (
          <ProposalDecisionForm
            lastProposalId={lastProposal}
            loadPending={(api) => createLoyaltyService(api).pendingPolicyProposals()}
            onCancel={close}
            onDone={done}
            decide={(id, approve, reasonCode) => (api) => createLoyaltyService(api).decidePolicy(id, approve, reasonCode)}
          />
        ) : null}
        {active !== null && typeof active === "object" ? (
          <DecisionForm onCancel={close} onDone={done} decide={(approve, reasonCode) => (api) => createLoyaltyService(api).decideComp(active.decide.id, approve, reasonCode)} />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function CompsPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <CompsContent />
    </ScreenGuard>
  );
}
