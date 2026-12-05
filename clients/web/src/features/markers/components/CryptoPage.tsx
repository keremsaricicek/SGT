"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useMyShift } from "@/shared/cage/useMyShift";
import { parsePositiveAmount } from "@/shared/format/decimal";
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
import { AmountField, CurrencyField, InstrumentField } from "@/shared/ui/MoneyFields";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { CryptoPurchase } from "../api/markersService";
import { CRYPTO_NETWORKS, CRYPTO_STATUSES, createCryptoService } from "../api/markersService";
import { useCryptoPurchases } from "../hooks/useMarkers";

const SCREEN = "crypto.purchase";
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const TARGETS = ["Chips", "Plaque"] as const;

function RequestForm({ defaultShiftId, onCancel, onDone }: { defaultShiftId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [playerId, setPlayerId] = useState("");
  const [shiftId, setShiftId] = useState(defaultShiftId);
  const [target, setTarget] = useState("Chips");
  const [network, setNetwork] = useState<string>(CRYPTO_NETWORKS[0]);
  const [txReference, setTxReference] = useState("");
  const [cryptoAmount, setCryptoAmount] = useState("");
  const [rate, setRate] = useState("");
  const [currency, setCurrency] = useState("TRY");
  const requestId = useRequestId(JSON.stringify([playerId, shiftId, target, network, txReference, cryptoAmount, rate, currency]));
  return (
    <OperationForm
      submitLabel={t("crypto.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const amount = parsePositiveAmount(cryptoAmount);
        const price = parsePositiveAmount(rate);
        if (!amount || !price || !playerId || !GUID.test(shiftId.trim())) return null;
        return (api) =>
          createCryptoService(api).request({
            requestId,
            playerId,
            shiftId: shiftId.trim(),
            target: target as "Chips",
            network,
            txReference: txReference.trim() || null,
            cryptoAmount: amount,
            rate: price,
            currency,
            reasonCode,
          });
      }}
    >
      <PlayerLookupField value={playerId} onChange={setPlayerId} />
      <TextField label={t("common.shift")} value={shiftId} onChange={(e) => setShiftId(e.target.value)} required className="span-all" />
      <SelectField label={t("crypto.network")} value={network} onChange={(e) => setNetwork(e.target.value)} required>
        {CRYPTO_NETWORKS.map((n) => (
          <option key={n} value={n}>
            {n}
          </option>
        ))}
      </SelectField>
      <TextField label={t("crypto.txReference")} value={txReference} onChange={(e) => setTxReference(e.target.value)} autoComplete="off" />
      <AmountField label={t("crypto.cryptoAmount")} value={cryptoAmount} onChange={setCryptoAmount} />
      <AmountField label={t("crypto.rate")} value={rate} onChange={setRate} />
      <CurrencyField value={currency} onChange={setCurrency} />
      <InstrumentField value={target} onChange={setTarget} options={TARGETS} />
    </OperationForm>
  );
}

function CryptoContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<"request" | CryptoPurchase | null>(null);
  const list = useCryptoPurchases(status, token);
  const mine = useMyShift();
  const close = () => setActive(null);
  const done = () => {
    close();
    setToken((n) => n + 1);
  };

  return (
    <Page
      title={t("crypto.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={
        <>
          <Can screen={SCREEN} action="request">
            <Button icon="add" onClick={() => setActive("request")}>{t("crypto.request")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? mine.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {CRYPTO_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<CryptoPurchase>
          label={t("crypto.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(c) => c.id}
          columns={[
            { key: "player", header: t("common.player"), cell: (c) => <code>{c.playerId.slice(0, 8)}</code> },
            { key: "network", header: t("crypto.network"), cell: (c) => c.network },
            { key: "tx", header: t("crypto.txReference"), cell: (c) => <code>{c.txReference || "—"}</code> },
            { key: "crypto", header: t("crypto.cryptoAmount"), align: "end", cell: (c) => <Amount value={c.cryptoAmount} /> },
            { key: "rate", header: t("crypto.rate"), align: "end", cell: (c) => <Amount value={c.rate} /> },
            { key: "amount", header: t("common.amount"), align: "end", cell: (c) => <><span className="muted">{c.currency}</span> <Amount value={c.amount} /></> },
            { key: "try", header: t("cashComps.tryAmount"), align: "end", cell: (c) => <Amount value={c.approvedTryEquivalent ?? c.tryEquivalent} /> },
            { key: "target", header: t("crypto.target"), cell: (c) => t(`instrument.${c.target as "Chips"}`) },
            { key: "status", header: t("common.status"), cell: (c) => <StatusBadge status={c.status} /> },
            { key: "at", header: t("common.requestedAt"), cell: (c) => formatDateTime(locale, c.requestedAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.decision")}</span>,
              className: "actions",
              cell: (c) =>
                c.status === "Pending" && policy.can(SCREEN, "approve") ? (
                  <Button size="small" onClick={() => setActive(c)}>{t("common.decide")}</Button>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={active === "request" ? t("crypto.request") : t("common.decision")} onClose={close}>
        {active === "request" ? <RequestForm defaultShiftId={mine.shiftId ?? ""} onCancel={close} onDone={done} /> : null}
        {active !== null && active !== "request" ? (
          <DecisionForm onCancel={close} onDone={done} decide={(approve, reasonCode) => (api) => createCryptoService(api).decide(active.id, approve, reasonCode)} />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function CryptoPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <CryptoContent />
    </ScreenGuard>
  );
}
