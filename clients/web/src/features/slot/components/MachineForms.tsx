"use client";

import { useState } from "react";
import { CURRENCIES } from "@/shared/format/decimal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { SelectField, TextField } from "@/shared/ui/form";
import { OperationForm } from "@/shared/ui/OperationForm";
import { createSlotService } from "../api/slotService";
import { normalizeAssetNumber, parseDenomination, parseHoldPercent } from "../api/slotRules";

/** Makine tanımı (slot.inventory:define). Kupür ve teorik hold metin olarak doğrulanıp gönderilir. */
export function DefineMachineForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [assetNumber, setAssetNumber] = useState("");
  const [location, setLocation] = useState("");
  const [brand, setBrand] = useState("");
  const [model, setModel] = useState("");
  const [denomination, setDenomination] = useState("");
  const [currency, setCurrency] = useState<string>("TRY");
  const [hold, setHold] = useState("");
  return (
    <OperationForm
      submitLabel={t("slot.inventory.define")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const asset = normalizeAssetNumber(assetNumber);
        const denom = parseDenomination(denomination);
        const holdValue = parseHoldPercent(hold);
        if (!asset || !denom || holdValue === null || !location.trim() || !brand.trim() || !model.trim()) return null;
        return (api) =>
          createSlotService(api).defineMachine(
            {
              assetNumber: asset,
              location: location.trim(),
              brand: brand.trim(),
              model: model.trim(),
              denomination: denom,
              currency,
              theoreticalHoldPercent: holdValue,
            },
            reasonCode,
          );
      }}
    >
      <TextField label={t("slot.field.assetNumber")} value={assetNumber} onChange={(e) => setAssetNumber(e.target.value)} required maxLength={32} autoComplete="off" />
      <TextField label={t("slot.field.location")} value={location} onChange={(e) => setLocation(e.target.value)} required maxLength={100} />
      <TextField label={t("slot.field.brand")} value={brand} onChange={(e) => setBrand(e.target.value)} required maxLength={60} />
      <TextField label={t("slot.field.model")} value={model} onChange={(e) => setModel(e.target.value)} required maxLength={60} />
      <TextField label={t("slot.field.denomination")} value={denomination} onChange={(e) => setDenomination(e.target.value)} required inputMode="decimal" placeholder="0.25" />
      <SelectField label={t("common.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)} required>
        {CURRENCIES.map((c) => (
          <option key={c} value={c}>{c}</option>
        ))}
      </SelectField>
      <TextField label={t("slot.field.holdPercent")} value={hold} onChange={(e) => setHold(e.target.value)} required inputMode="decimal" placeholder="8.00" />
      <p className="hint">{t("slot.define.hint")}</p>
    </OperationForm>
  );
}
