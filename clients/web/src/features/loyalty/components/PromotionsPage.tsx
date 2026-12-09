"use client";

import { useMemo, useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useCurrentUserId } from "@/shared/auth/useCurrentUserId";
import { parsePositiveAmount, newRequestId } from "@/shared/format/decimal";
import { formatDate, localInputToIso } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n, useT } from "@/shared/i18n/I18nProvider";
import { PlayerLookupField } from "@/shared/lookup/PlayerLookupField";
import { Badge } from "@/shared/ui/Badge";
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
import type { CouponView, DefinePromotionInput, PromotionView } from "../api/promoService";
import { createPromoService } from "../api/promoService";

const SCREEN = "loyalty.promotions";
const COUPON_STATUSES = ["PendingApproval", "Issued", "Redeemed", "Voided"] as const;

function CampaignForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const [promotionId] = useState(newRequestId);
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [value, setValue] = useState("");
  const [currency, setCurrency] = useState("TRY");
  const [validUntil, setValidUntil] = useState("");
  const [totalLimit, setTotalLimit] = useState("");
  const [perPlayerLimit, setPerPlayerLimit] = useState("");
  return (
    <OperationForm
      submitLabel={t("promo.define")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const amount = parsePositiveAmount(value);
        const iso = localInputToIso(validUntil);
        const total = Number(totalLimit);
        const perPlayer = Number(perPlayerLimit);
        if (!code.trim() || !name.trim() || !amount || !iso || !Number.isInteger(total) || total <= 0 || !Number.isInteger(perPlayer) || perPlayer <= 0) return null;
        const body: DefinePromotionInput = {
          promotionId,
          code: code.trim(),
          name: name.trim(),
          value: amount,
          currency,
          validUntil: iso,
          totalLimit: total,
          perPlayerLimit: perPlayer,
          reasonCode,
        };
        return (api) => createPromoService(api).defineCampaign(body);
      }}
    >
      <TextField label={t("promo.code")} value={code} onChange={(e) => setCode(e.target.value)} required />
      <TextField label={t("promo.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <AmountField label={t("promo.value")} value={value} onChange={setValue} />
      <CurrencyField value={currency} onChange={setCurrency} />
      <TextField label={t("promo.validUntil")} type="datetime-local" value={validUntil} onChange={(e) => setValidUntil(e.target.value)} required />
      <TextField label={t("promo.totalLimit")} type="number" min={1} value={totalLimit} onChange={(e) => setTotalLimit(e.target.value)} required />
      <TextField label={t("promo.perPlayerLimit")} type="number" min={1} value={perPlayerLimit} onChange={(e) => setPerPlayerLimit(e.target.value)} required />
    </OperationForm>
  );
}

function ActiveForm({ promotion, onCancel, onDone }: { promotion: PromotionView; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const next = !promotion.isActive;
  return (
    <OperationForm
      submitLabel={next ? t("promo.activate") : t("promo.deactivate")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (api) => createPromoService(api).setCampaignActive(promotion.id, next, reasonCode)}
    >
      <p className="span-all">{promotion.name}</p>
    </OperationForm>
  );
}

function IssueForm({ promotion, onCancel, onDone }: { promotion: PromotionView; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const [playerId, setPlayerId] = useState("");
  const couponId = useRequestId(`${promotion.id}:${playerId}`);
  return (
    <OperationForm
      submitLabel={t("promo.issue")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        if (!playerId) return null;
        return (api) => createPromoService(api).issueCoupon(promotion.id, couponId, playerId, reasonCode);
      }}
    >
      <PlayerLookupField value={playerId} onChange={setPlayerId} />
    </OperationForm>
  );
}

interface Redeemed {
  readonly currency: string;
  readonly amount: string;
}

function RedeemForm({ onCancel, onDone }: { onCancel: () => void; onDone: (redeemed: Redeemed) => void }) {
  const t = useT();
  const [code, setCode] = useState("");
  const redeemRequestId = useRequestId(`redeem:${code.trim().toUpperCase()}`);
  return (
    <OperationForm
      submitLabel={t("promo.redeem")}
      onCancel={onCancel}
      onDone={(result) => {
        const value = result as Partial<Redeemed> | undefined;
        onDone({ currency: value?.currency ?? "", amount: String(value?.amount ?? "") });
      }}
      build={(reasonCode) => {
        if (!code.trim()) return null;
        return (api) => createPromoService(api).redeemCoupon(redeemRequestId, code.trim().toUpperCase(), reasonCode);
      }}
    >
      <TextField label={t("promo.couponCode")} value={code} onChange={(e) => setCode(e.target.value)} required className="span-all" />
    </OperationForm>
  );
}

type Active =
  | { readonly kind: "define" }
  | { readonly kind: "redeem" }
  | { readonly kind: "decide"; readonly promotion: PromotionView }
  | { readonly kind: "active"; readonly promotion: PromotionView }
  | { readonly kind: "issue"; readonly promotion: PromotionView }
  | { readonly kind: "void"; readonly coupon: CouponView }
  | { readonly kind: "couponDecide"; readonly coupon: CouponView }
  | null;

function PromotionsContent() {
  const t = useT();
  const { locale } = useI18n();
  const { policy: access } = useAccess();
  const me = useCurrentUserId();
  const [status, setStatus] = useState("");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<Active>(null);
  const [redeemed, setRedeemed] = useState<Redeemed | null>(null);
  const campaigns = useApiQuery(`loyalty/promotions#${token}`, (api) => createPromoService(api).campaigns());
  const coupons = useCursorList<CouponView>(`loyalty/coupons?${status}#${token}`, (api, cursor) => createPromoService(api).coupons(status, cursor));
  const names = useMemo(() => new Map((campaigns.data ?? []).map((p) => [p.id, p.name])), [campaigns.data]);
  const close = () => setActive(null);
  const done = () => {
    close();
    setToken((n) => n + 1);
  };
  const title =
    active?.kind === "define" ? t("promo.define")
    : active?.kind === "redeem" ? t("promo.redeem")
    : active?.kind === "issue" ? t("promo.issue")
    : active?.kind === "active" ? (active.promotion.isActive ? t("promo.deactivate") : t("promo.activate"))
    : active?.kind === "void" ? t("promo.void")
    : t("common.decision");

  return (
    <Page
      title={t("promo.title")}
      meta={campaigns.data ? t("common.records", { count: campaigns.data.length }) : null}
      actions={
        <>
          <Can screen={SCREEN} action="define">
            <Button icon="add" onClick={() => setActive({ kind: "define" })}>{t("promo.define")}</Button>
          </Can>
          <Can screen={SCREEN} action="redeem">
            <Button onClick={() => setActive({ kind: "redeem" })}>{t("promo.redeem")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={campaigns.error ?? coupons.error} />
      {redeemed ? (
        <p className="info-note">
          {t("promo.redeemed")}: <span className="muted">{redeemed.currency}</span> <Amount value={redeemed.amount} />
        </p>
      ) : null}
      <Section title={t("promo.campaigns")} flush>
        <DataGrid<PromotionView>
          label={t("promo.campaigns")}
          rows={campaigns.data}
          loading={campaigns.loading}
          rowKey={(p) => p.id}
          columns={[
            { key: "code", header: t("promo.code"), cell: (p) => <code>{p.code}</code> },
            { key: "name", header: t("promo.name"), className: "wrap", cell: (p) => p.name },
            { key: "value", header: t("promo.value"), align: "end", cell: (p) => <><span className="muted">{p.currency}</span> <Amount value={p.value} /></> },
            { key: "valid", header: t("promo.validUntil"), cell: (p) => formatDate(locale, p.validUntil) },
            { key: "limits", header: t("promo.issuedOf"), align: "end", cell: (p) => `${p.issuedCount} / ${p.totalLimit}` },
            { key: "active", header: t("promo.publication"), cell: (p) => <Badge tone={p.isActive ? "success" : "neutral"}>{p.isActive ? t("promo.active") : t("promo.passive")}</Badge> },
            { key: "requester", header: t("common.requestedBy"), cell: (p) => p.requestedByName ?? "—" },
            { key: "approval", header: t("common.status"), cell: (p) => <StatusBadge status={p.approval} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.decision")}</span>,
              className: "actions",
              cell: (p) => (
                <span className="row-actions">
                  {p.approval === "Pending" && access.can(SCREEN, "approve") && p.requestedBy !== me ? (
                    <Button size="small" onClick={() => setActive({ kind: "decide", promotion: p })}>{t("common.decide")}</Button>
                  ) : null}
                  {p.approval === "Approved" && access.can(SCREEN, "define") ? (
                    <Button size="small" onClick={() => setActive({ kind: "active", promotion: p })}>{p.isActive ? t("promo.deactivate") : t("promo.activate")}</Button>
                  ) : null}
                  {p.approval === "Approved" && p.isActive && access.can(SCREEN, "issue") ? (
                    <Button size="small" onClick={() => setActive({ kind: "issue", promotion: p })}>{t("promo.issue")}</Button>
                  ) : null}
                </span>
              ),
            },
          ]}
        />
      </Section>
      <Section title={t("promo.coupons")} flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {COUPON_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<CouponView>
          label={t("promo.coupons")}
          rows={coupons.items}
          loading={coupons.loading}
          rowKey={(c) => c.id}
          columns={[
            { key: "code", header: t("promo.couponCode"), cell: (c) => <code>{c.code}</code> },
            { key: "promo", header: t("promo.campaign"), cell: (c) => names.get(c.promotionId) ?? "—" },
            { key: "amount", header: t("common.amount"), align: "end", cell: (c) => <><span className="muted">{c.currency}</span> <Amount value={c.amount} /></> },
            { key: "expires", header: t("promo.expiresAt"), cell: (c) => formatDate(locale, c.expiresAt) },
            { key: "issuer", header: t("promo.issuedBy"), cell: (c) => c.issuedByName ?? "—" },
            { key: "status", header: t("common.status"), cell: (c) => <StatusBadge status={c.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.decision")}</span>,
              className: "actions",
              cell: (c) => (
                <span className="row-actions">
                  {c.status === "PendingApproval" && access.can(SCREEN, "approve") && c.issuedBy !== me ? (
                    <Button size="small" onClick={() => setActive({ kind: "couponDecide", coupon: c })}>{t("common.decide")}</Button>
                  ) : null}
                  {c.status === "Issued" && access.can(SCREEN, "void") ? (
                    <Button size="small" variant="danger" onClick={() => setActive({ kind: "void", coupon: c })}>{t("promo.void")}</Button>
                  ) : null}
                </span>
              ),
            },
          ]}
        />
        <LoadMore show={coupons.hasMore} pending={coupons.loadingMore} onClick={() => void coupons.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={title} onClose={close}>
        {active?.kind === "define" ? <CampaignForm onCancel={close} onDone={done} /> : null}
        {active?.kind === "redeem" ? (
          <RedeemForm
            onCancel={close}
            onDone={(amount) => {
              setRedeemed(amount);
              done();
            }}
          />
        ) : null}
        {active?.kind === "decide" ? (
          <DecisionForm onCancel={close} onDone={done} decide={(approve, reasonCode) => (api) => createPromoService(api).decideCampaign(active.promotion.id, approve, reasonCode)} />
        ) : null}
        {active?.kind === "active" ? <ActiveForm promotion={active.promotion} onCancel={close} onDone={done} /> : null}
        {active?.kind === "issue" ? <IssueForm promotion={active.promotion} onCancel={close} onDone={done} /> : null}
        {active?.kind === "void" ? (
          <OperationForm submitLabel={t("promo.void")} onCancel={close} onDone={done} build={(reasonCode) => (api) => createPromoService(api).voidCoupon(active.coupon.id, reasonCode)}>
            <p className="span-all">{active.coupon.code}</p>
          </OperationForm>
        ) : null}
        {active?.kind === "couponDecide" ? (
          <DecisionForm onCancel={close} onDone={done} decide={(approve, reasonCode) => (api) => createPromoService(api).decideCoupon(active.coupon.id, approve, reasonCode)} />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function PromotionsPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <PromotionsContent />
    </ScreenGuard>
  );
}
