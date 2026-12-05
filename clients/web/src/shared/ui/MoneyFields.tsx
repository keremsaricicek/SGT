"use client";

import type { InputHTMLAttributes } from "react";
import { CURRENCIES, INSTRUMENTS } from "@/shared/format/decimal";
import { useT } from "@/shared/i18n/I18nProvider";
import { SelectField, TextField } from "./form";

interface ValueProps {
  readonly value: string;
  readonly onChange: (value: string) => void;
}

export function CurrencyField({ value, onChange, label }: ValueProps & { label?: string }) {
  const t = useT();
  return (
    <SelectField label={label ?? t("common.currency")} value={value} onChange={(e) => onChange(e.target.value)} required>
      {CURRENCIES.map((c) => (
        <option key={c} value={c}>
          {c}
        </option>
      ))}
    </SelectField>
  );
}

export function InstrumentField({ value, onChange, options = INSTRUMENTS }: ValueProps & { options?: readonly string[] }) {
  const t = useT();
  return (
    <SelectField label={t("money.instrument")} value={value} onChange={(e) => onChange(e.target.value)} required>
      {options.map((i) => (
        <option key={i} value={i}>
          {t(`instrument.${i as "Cash"}`)}
        </option>
      ))}
    </SelectField>
  );
}

/** Tutar alanı: ondalık virgül/nokta kabul edilir; doğrulama gönderimde yapılır. */
export function AmountField({ value, onChange, label, ...rest }: ValueProps & { label?: string } & Omit<InputHTMLAttributes<HTMLInputElement>, "value" | "onChange">) {
  const t = useT();
  return (
    <TextField
      label={label ?? t("common.amount")}
      inputMode="decimal"
      autoComplete="off"
      required
      value={value}
      onChange={(e) => onChange(e.target.value)}
      {...rest}
    />
  );
}
