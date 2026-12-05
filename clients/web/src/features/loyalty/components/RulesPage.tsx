"use client";

import { useState } from "react";
import type { ReactNode } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { newRequestId, parsePositiveAmount } from "@/shared/format/decimal";
import { formatInteger, todayLocal } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { AmountField } from "@/shared/ui/MoneyFields";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { ExpiryResult, LoyaltyRules } from "../api/loyaltyService";
import { createLoyaltyService } from "../api/loyaltyService";
import { useLoyaltyRules } from "../hooks/useLoyalty";
import { ProposalDecisionForm } from "./ProposalDecisionForm";

const SCREEN = "loyalty.rules";
const INTEGER = /^\d+$/;

type IntegerKey = "minRedeemPoints" | "maxRedeemPoints" | "silverFrom" | "goldFrom" | "platinumFrom" | "expiryMonths";
const INTEGER_FIELDS: readonly IntegerKey[] = ["minRedeemPoints", "maxRedeemPoints", "silverFrom", "goldFrom", "platinumFrom", "expiryMonths"];

function RulesForm({ current, onCancel, onDone }: { current: LoyaltyRules; onCancel: () => void; onDone: (proposalId: string) => void }) {
  const { t } = useI18n();
  const [tryPerPoint, setTryPerPoint] = useState(String(current.tryPerPoint));
  const [ints, setInts] = useState<Record<IntegerKey, string>>(() => Object.fromEntries(INTEGER_FIELDS.map((k) => [k, String(current[k])])) as Record<IntegerKey, string>);
  const [proposalId] = useState(newRequestId);
  return (
    <OperationForm
      submitLabel={t("loyalty.propose")}
      onCancel={onCancel}
      onDone={() => onDone(proposalId)}
      build={(reasonCode) => {
        const price = parsePositiveAmount(tryPerPoint);
        if (!price || INTEGER_FIELDS.some((k) => !INTEGER.test(ints[k].trim()))) return null;
        const n = (k: IntegerKey) => Number(ints[k].trim());
        return (api) =>
          createLoyaltyService(api).proposeRules({
            proposalId,
            tryPerPoint: price,
            minRedeemPoints: n("minRedeemPoints"),
            maxRedeemPoints: n("maxRedeemPoints"),
            silverFrom: n("silverFrom"),
            goldFrom: n("goldFrom"),
            platinumFrom: n("platinumFrom"),
            expiryMonths: n("expiryMonths"),
            reasonCode,
          });
      }}
    >
      <AmountField label={t("rules.tryPerPoint")} value={tryPerPoint} onChange={setTryPerPoint} />
      {INTEGER_FIELDS.map((k) => (
        <TextField key={k} label={t(`rules.${k}`)} inputMode="numeric" value={ints[k]} onChange={(e) => setInts((s) => ({ ...s, [k]: e.target.value }))} required autoComplete="off" />
      ))}
    </OperationForm>
  );
}

function ExpiryForm({ onCancel, onDone }: { onCancel: () => void; onDone: (result: ExpiryResult | undefined) => void }) {
  const { t } = useI18n();
  const [day, setDay] = useState(todayLocal());
  return (
    <OperationForm
      submitLabel={t("rules.runExpiry")}
      onCancel={onCancel}
      onDone={(result) => onDone(result as ExpiryResult | undefined)}
      build={(reasonCode) => (day ? (api) => createLoyaltyService(api).expirePoints({ day, batchSize: null, reasonCode }) : null)}
    >
      <TextField label={t("common.date")} type="date" value={day} onChange={(e) => setDay(e.target.value)} required />
    </OperationForm>
  );
}

type Active = "propose" | "decision" | "expiry" | null;

function RulesContent() {
  const { t, locale } = useI18n();
  const [active, setActive] = useState<Active>(null);
  const [token, setToken] = useState(0);
  const [lastProposal, setLastProposal] = useState("");
  const [expiry, setExpiry] = useState<ExpiryResult | null>(null);
  const rules = useLoyaltyRules(token);
  const close = () => setActive(null);
  const data = rules.data;
  const cells: [string, ReactNode][] = data
    ? [
        [t("rules.version"), String(data.version)],
        [t("rules.tryPerPoint"), <Amount key="p" value={data.tryPerPoint} />],
        [t("rules.minRedeemPoints"), formatInteger(locale, data.minRedeemPoints)],
        [t("rules.maxRedeemPoints"), formatInteger(locale, data.maxRedeemPoints)],
        [t("rules.silverFrom"), formatInteger(locale, data.silverFrom)],
        [t("rules.goldFrom"), formatInteger(locale, data.goldFrom)],
        [t("rules.platinumFrom"), formatInteger(locale, data.platinumFrom)],
        [t("rules.expiryMonths"), formatInteger(locale, data.expiryMonths)],
      ]
    : [];
  return (
    <Page
      title={t("rules.title")}
      meta={t("settings.fourEyes")}
      actions={
        <>
          <Can screen={SCREEN} action="propose">
            <Button icon="add" disabled={!data} onClick={() => setActive("propose")}>{t("loyalty.propose")}</Button>
          </Can>
          <Can screen={SCREEN} action="approve">
            <Button onClick={() => setActive("decision")}>{t("common.decide")}</Button>
          </Can>
          <Can screen={SCREEN} action="run_expiry">
            <Button onClick={() => setActive("expiry")}>{t("rules.runExpiry")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={rules.error} />
      {lastProposal ? <p className="info-note">{t("loyalty.proposalCreated")}: <code>{lastProposal}</code></p> : null}
      {expiry ? (
        <p className="info-note">
          {t("rules.expiryResult", { checked: expiry.accountsChecked, expired: expiry.accountsExpired, points: String(expiry.pointsExpired) })}
        </p>
      ) : null}
      <Section title={t("rules.current")}>
        <dl className="props">
          {cells.map(([label, value]) => (
            <div key={label}>
              <dt>{label}</dt>
              <dd>{value}</dd>
            </div>
          ))}
        </dl>
      </Section>
      <OperationDialog open={active !== null} title={active === "propose" ? t("loyalty.propose") : active === "expiry" ? t("rules.runExpiry") : t("common.decision")} onClose={close}>
        {active === "propose" && data ? (
          <RulesForm
            current={data}
            onCancel={close}
            onDone={(id) => {
              setLastProposal(id);
              close();
            }}
          />
        ) : null}
        {active === "decision" ? (
          <ProposalDecisionForm
            lastProposalId={lastProposal}
            loadPending={(api) => createLoyaltyService(api).pendingRuleProposals()}
            onCancel={close}
            onDone={() => {
              close();
              setToken((n) => n + 1);
            }}
            decide={(id, approve, reasonCode) => (api) => createLoyaltyService(api).decideRules(id, approve, reasonCode)}
          />
        ) : null}
        {active === "expiry" ? (
          <ExpiryForm
            onCancel={close}
            onDone={(result) => {
              setExpiry(result ?? null);
              close();
            }}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function RulesPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <RulesContent />
    </ScreenGuard>
  );
}
