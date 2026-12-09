"use client";

import { useT } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { AmountField, CurrencyField, InstrumentField } from "@/shared/ui/MoneyFields";
import type { AmountLine } from "./amountLines";
import { emptyLine } from "./amountLines";

/** Araç / para birimi / tutar satırları; satır eklenir ve silinir. */
export function AmountLinesField({ lines, onChange }: { lines: readonly AmountLine[]; onChange: (lines: AmountLine[]) => void }) {
  const t = useT();
  const set = (index: number, patch: Partial<AmountLine>) => onChange(lines.map((l, i) => (i === index ? { ...l, ...patch } : l)));
  return (
    <fieldset className="span-all lines">
      <legend>{t("common.linesTitle")}</legend>
      {lines.map((line, index) => (
        <div className="form-grid line" key={index}>
          <InstrumentField value={line.instrument} onChange={(instrument) => set(index, { instrument })} />
          <CurrencyField value={line.currency} onChange={(currency) => set(index, { currency })} />
          <AmountField value={line.amount} onChange={(amount) => set(index, { amount })} />
          {lines.length > 1 ? (
            <div className="line-remove">
              <Button size="small" onClick={() => onChange(lines.filter((_, i) => i !== index))}>
                {t("common.removeLine")}
              </Button>
            </div>
          ) : null}
        </div>
      ))}
      <Button size="small" icon="add" onClick={() => onChange([...lines, emptyLine()])}>
        {t("common.addLine")}
      </Button>
    </fieldset>
  );
}
