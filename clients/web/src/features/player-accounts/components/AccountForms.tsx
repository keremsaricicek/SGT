"use client";

import { useState } from "react";
import { parsePositiveAmount } from "@/shared/format/decimal";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useT } from "@/shared/i18n/I18nProvider";
import { TextField } from "@/shared/ui/form";
import { AmountField, CurrencyField, InstrumentField } from "@/shared/ui/MoneyFields";
import { OperationForm } from "@/shared/ui/OperationForm";
import { createPlayerAccountsService } from "../api/playerAccountsService";

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const CHIP_INSTRUMENTS = ["Chips", "Plaque"] as const;

interface FormProps {
  readonly playerId: string;
  readonly onCancel: () => void;
  readonly onDone: () => void;
}

/** Buy-in (nakit alınır, chip/plak hesaba yazılır) ve cash-out (chip/plak alınır, nakit ödenir). */
export function CageForm({ mode, playerId, defaultShiftId, onCancel, onDone }: FormProps & { mode: "buyIn" | "cashOut"; defaultShiftId: string }) {
  const t = useT();
  const [shiftId, setShiftId] = useState(defaultShiftId);
  const [instrument, setInstrument] = useState("Chips");
  const [currency, setCurrency] = useState("TRY");
  const [amount, setAmount] = useState("");
  const requestId = useRequestId(JSON.stringify([mode, shiftId, instrument, currency, amount]));
  return (
    <OperationForm
      submitLabel={mode === "buyIn" ? t("kind.BuyIn") : t("kind.CashOut")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        if (!value || !GUID.test(shiftId.trim())) return null;
        const body = { requestId, shiftId: shiftId.trim(), instrument: instrument as "Chips", currency, amount: value, reasonCode };
        return (api) => (mode === "buyIn" ? createPlayerAccountsService(api).buyIn(playerId, body) : createPlayerAccountsService(api).cashOut(playerId, body));
      }}
    >
      <TextField label={t("common.shift")} value={shiftId} onChange={(e) => setShiftId(e.target.value)} required className="span-all" />
      <InstrumentField value={instrument} onChange={setInstrument} options={CHIP_INSTRUMENTS} />
      <CurrencyField value={currency} onChange={setCurrency} />
      <AmountField value={amount} onChange={setAmount} />
    </OperationForm>
  );
}

export function PlaqueForm({ playerId, onCancel, onDone }: FormProps) {
  const t = useT();
  const [tableCode, setTableCode] = useState("");
  const [currency, setCurrency] = useState("TRY");
  const [amount, setAmount] = useState("");
  const requestId = useRequestId(JSON.stringify([tableCode, currency, amount]));
  return (
    <OperationForm
      submitLabel={t("kind.PlaqueExchange")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        if (!value || !tableCode.trim()) return null;
        return (api) => createPlayerAccountsService(api).exchangePlaque(playerId, { requestId, tableCode: tableCode.trim(), currency, amount: value, reasonCode });
      }}
    >
      <TextField label={t("accounts.table")} value={tableCode} onChange={(e) => setTableCode(e.target.value)} required />
      <CurrencyField value={currency} onChange={setCurrency} />
      <AmountField value={amount} onChange={setAmount} />
    </OperationForm>
  );
}

export function DiscountForm({ playerId, onCancel, onDone }: FormProps) {
  const t = useT();
  const [currency, setCurrency] = useState("TRY");
  const [amount, setAmount] = useState("");
  const [note, setNote] = useState("");
  const requestId = useRequestId(JSON.stringify([currency, amount, note]));
  return (
    <OperationForm
      submitLabel={t("accounts.requestDiscount")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        if (!value) return null;
        return (api) => createPlayerAccountsService(api).requestDiscount(playerId, { requestId, currency, amount: value, note: note.trim() || null, reasonCode });
      }}
    >
      <CurrencyField value={currency} onChange={setCurrency} />
      <AmountField value={amount} onChange={setAmount} label={t("accounts.lossBase")} />
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} className="span-all" />
    </OperationForm>
  );
}
