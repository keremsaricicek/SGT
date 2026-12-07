"use client";

import { useState } from "react";
import { ShiftSelectField } from "@/shared/cage/ShiftSelectField";
import { parsePositiveAmount, newRequestId } from "@/shared/format/decimal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { CurrencyField, AmountField } from "@/shared/ui/MoneyFields";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { OperationForm } from "@/shared/ui/OperationForm";
import { TextField } from "@/shared/ui/form";
import { Amount } from "@/shared/ui/layout";
import { createTitoService } from "../api/titoService";
import type { TitoPayout } from "../api/titoService";
import { localInputToIso, nowLocalInput, parseValidityDays } from "../api/titoRules";

interface FormProps {
  readonly onCancel: () => void;
  readonly onDone: (result?: unknown) => void;
}

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Elle bilet basımı (slot.tito:issue_manual). Bilet kimliği form açılınca bir kez üretilir (yeniden denemede çift kayıt olmaz). */
export function IssueTicketForm({ onCancel, onDone }: FormProps) {
  const { t } = useI18n();
  const [ticketId] = useState(() => newRequestId());
  const [validation, setValidation] = useState("");
  const [asset, setAsset] = useState("");
  const [amount, setAmount] = useState("");
  const [currency, setCurrency] = useState("TRY");
  const [issuedAt, setIssuedAt] = useState(() => nowLocalInput());
  const [days, setDays] = useState("");
  return (
    <OperationForm
      submitLabel={t("tito.issue.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const parsedAmount = parsePositiveAmount(amount);
        const parsedIssued = localInputToIso(issuedAt);
        const parsedDays = parseValidityDays(days);
        if (!validation.trim() || !asset.trim() || !parsedAmount || !parsedIssued || parsedDays === undefined) return null;
        const input = {
          ticketId,
          validationNumber: validation.trim(),
          assetNumber: asset.trim(),
          amount: parsedAmount,
          currency,
          issuedAt: parsedIssued,
          validityDays: parsedDays,
        };
        return (api) => createTitoService(api).issue(input, reasonCode);
      }}
    >
      <p className="hint span-all">{t("tito.issue.hint")}</p>
      <TextField label={t("tito.issue.validation")} required value={validation} onChange={(e) => setValidation(e.target.value)} autoComplete="off" />
      <TextField label={t("tito.issue.asset")} required value={asset} onChange={(e) => setAsset(e.target.value)} autoComplete="off" />
      <AmountField value={amount} onChange={setAmount} />
      <CurrencyField value={currency} onChange={setCurrency} />
      <TextField label={t("tito.col.issuedAt")} type="datetime-local" required value={issuedAt} onChange={(e) => setIssuedAt(e.target.value)} />
      <TextField label={t("tito.issue.validityDays")} inputMode="numeric" value={days} onChange={(e) => setDays(e.target.value)} />
    </OperationForm>
  );
}

/** Makineden bozdurma kaydı (slot.tito:machine_redeem). */
export function MachineRedeemForm({ onCancel, onDone }: FormProps) {
  const { t } = useI18n();
  const [validation, setValidation] = useState("");
  const [asset, setAsset] = useState("");
  return (
    <OperationForm
      submitLabel={t("tito.machine.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        if (!validation.trim() || !asset.trim()) return null;
        const v = validation.trim();
        const a = asset.trim();
        return (api) => createTitoService(api).machineRedeem(v, a, reasonCode);
      }}
    >
      <p className="hint span-all">{t("tito.machine.hint")}</p>
      <TextField label={t("tito.issue.validation")} required value={validation} onChange={(e) => setValidation(e.target.value)} autoComplete="off" />
      <TextField label={t("tito.issue.asset")} required value={asset} onChange={(e) => setAsset(e.target.value)} autoComplete="off" />
    </OperationForm>
  );
}

/** Süre dolumu: süresi dolan biletleri işaretler; sonuç sayısı ve "daha var" bilgisi çağıranda gösterilir. */
export function ExpireForm({ onCancel, onDone }: { onCancel: () => void; onDone: (result?: unknown) => void }) {
  const { t } = useI18n();
  return (
    <OperationForm submitLabel={t("tito.expire.submit")} onCancel={onCancel} onDone={onDone} build={(reasonCode) => (api) => createTitoService(api).expire(reasonCode)}>
      <p className="hint span-all">{t("tito.expire.hint")}</p>
    </OperationForm>
  );
}

/** İptal talebi (slot.tito:void): ikinci kullanıcının onayını bekler. */
export function VoidRequestForm({ ticketId, onCancel, onDone }: FormProps & { ticketId: string }) {
  const { t } = useI18n();
  const [note, setNote] = useState("");
  return (
    <OperationForm
      submitLabel={t("tito.void.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        if (!note.trim()) return null;
        const text = note.trim();
        return (api) => createTitoService(api).requestVoid(ticketId, text, reasonCode);
      }}
    >
      <p className="hint span-all">{t("tito.void.hint")}</p>
      <TextField label={t("tito.col.note")} required value={note} onChange={(e) => setNote(e.target.value)} />
    </OperationForm>
  );
}

/** İptal ya da bozdurma kararı (dört göz): onayla/reddet + gerekçe. Talep sahibine sunucu karar verdirmez. */
export function VoidDecisionForm({ ticketId, summary, onCancel, onDone }: FormProps & { ticketId: string; summary: string }) {
  const { t } = useI18n();
  return (
    <DecisionForm onCancel={onCancel} onDone={() => onDone()} decide={(approve, reasonCode) => (api) => createTitoService(api).decideVoid(ticketId, approve, reasonCode)}>
      {summary ? <p className="span-all">{t("tito.decision.pending")}: {summary}</p> : null}
    </DecisionForm>
  );
}

export function RedeemDecisionForm({ ticketId, summary, onCancel, onDone }: FormProps & { ticketId: string; summary: string }) {
  const { t } = useI18n();
  return (
    <DecisionForm onCancel={onCancel} onDone={() => onDone()} decide={(approve, reasonCode) => (api) => createTitoService(api).decideRedeem(ticketId, approve, reasonCode)}>
      {summary ? <p className="span-all">{t("tito.decision.pending")}: {summary}</p> : null}
    </DecisionForm>
  );
}

/** Kasada bozdurma talebi (cage.tito:redeem). Eşik üstü tutar dört göz onayına düşer; sonuç çağıranda gösterilir. */
export function RedeemForm({ onCancel, onDone }: { onCancel: () => void; onDone: (result?: unknown) => void }) {
  const { t } = useI18n();
  const [validation, setValidation] = useState("");
  return (
    <OperationForm
      submitLabel={t("tito.redeem.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        if (!validation.trim()) return null;
        const v = validation.trim();
        return (api) => createTitoService(api).redeemAtCage(v, reasonCode);
      }}
    >
      <p className="hint span-all">{t("tito.redeem.hint")}</p>
      <TextField label={t("tito.issue.validation")} required value={validation} onChange={(e) => setValidation(e.target.value)} autoComplete="off" />
    </OperationForm>
  );
}

/** Nakit ödeme (cage.tito:redeem): açık vardiya seçilir; kimlik elle yazılmaz. */
export function PayoutForm({ payout, defaultShiftId, onCancel, onDone }: FormProps & { payout: TitoPayout; defaultShiftId: string }) {
  const { t } = useI18n();
  const [shiftId, setShiftId] = useState(defaultShiftId);
  return (
    <OperationForm
      submitLabel={t("tito.payout.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (GUID.test(shiftId.trim()) ? (api) => createTitoService(api).pay(payout.id, shiftId.trim(), reasonCode) : null)}
    >
      <p className="span-all">
        {payout.currency} <Amount value={payout.amount} />
      </p>
      <ShiftSelectField value={shiftId} onChange={setShiftId} />
      <p className="hint span-all">{t("tito.payout.hint")}</p>
    </OperationForm>
  );
}
