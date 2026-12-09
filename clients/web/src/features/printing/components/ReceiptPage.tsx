"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { parsePositiveAmount } from "@/shared/format/decimal";
import { useApiMutation } from "@/shared/hooks/useApiMutation";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { CurrencyField, AmountField } from "@/shared/ui/MoneyFields";
import { TextField, SelectField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createPrintService, downloadPdf } from "@/shared/print/printService";
import type { PrintLang, ReceiptBody } from "@/shared/print/printService";
import { SCREEN_RECEIPT } from "@/shared/print/screens";

interface Line {
  readonly key: number;
  readonly description: string;
  readonly amount: string;
  readonly currency: string;
}

const MAX_LINES = 20;

function ReceiptContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [receiptNo, setReceiptNo] = useState("");
  const [payer, setPayer] = useState("");
  const [lang, setLang] = useState<PrintLang>(locale);
  const [lines, setLines] = useState<Line[]>([{ key: 1, description: "", amount: "", currency: "TRY" }]);
  const [nextKey, setNextKey] = useState(2);
  const [invalid, setInvalid] = useState(false);
  const canPrint = policy.can(SCREEN_RECEIPT, "print");
  const mutation = useApiMutation(
    (api, input: { body: ReceiptBody; lang: PrintLang; name: string }) => createPrintService(api).receipt(input.body, input.lang),
    (blob, input) => downloadPdf(blob, input.name),
  );

  const update = (key: number, patch: Partial<Line>) => setLines((rows) => rows.map((r) => (r.key === key ? { ...r, ...patch } : r)));
  const submit = () => {
    const parsed = lines.map((l) => ({ description: l.description.trim(), amount: parsePositiveAmount(l.amount), currency: l.currency }));
    const valid = receiptNo.trim().length > 0 && parsed.length > 0 && parsed.every((l) => l.description.length > 0 && l.amount !== null);
    setInvalid(!valid);
    if (!valid) return;
    const body: ReceiptBody = {
      receiptNo: receiptNo.trim(),
      payerName: payer.trim() || null,
      lines: parsed.map((l) => ({ description: l.description, amount: l.amount as string, currency: l.currency })),
    };
    void mutation.run({ body, lang, name: `makbuz-${body.receiptNo}` });
  };

  return (
    <Page title={t("print.receipt.title")}>
      <p className="hint">{t("print.receipt.hint")}</p>
      <ProblemAlert error={mutation.error} />
      <Section title={t("print.receipt.title")}>
        <form
          className="action-form"
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            submit();
          }}
        >
          <div className="form-grid">
            <TextField label={t("print.receipt.no")} required maxLength={50} value={receiptNo} onChange={(e) => setReceiptNo(e.target.value)} autoComplete="off" />
            <TextField label={t("print.receipt.payer")} maxLength={120} value={payer} onChange={(e) => setPayer(e.target.value)} autoComplete="off" />
            <SelectField label={t("print.lang")} value={lang} onChange={(e) => setLang(e.target.value as PrintLang)}>
              <option value="tr">{t("print.lang.tr")}</option>
              <option value="en">{t("print.lang.en")}</option>
            </SelectField>
            {lines.map((line, index) => (
              <div key={line.key} className="span-all">
                <TextField
                  label={`${t("print.receipt.description")} ${index + 1}`}
                  required
                  maxLength={200}
                  value={line.description}
                  onChange={(e) => update(line.key, { description: e.target.value })}
                />
                <AmountField label={t("common.amount")} value={line.amount} onChange={(v) => update(line.key, { amount: v })} />
                <CurrencyField value={line.currency} onChange={(v) => update(line.key, { currency: v })} />
                {lines.length > 1 ? (
                  <Button size="small" onClick={() => setLines((rows) => rows.filter((r) => r.key !== line.key))}>
                    {t("common.removeLine")}
                  </Button>
                ) : null}
              </div>
            ))}
          </div>
          {invalid ? <p className="field-error">{lines.length === 0 ? t("print.receipt.noLines") : t("common.invalidInput")}</p> : null}
          <div className="form-actions">
            {lines.length < MAX_LINES ? (
              <Button onClick={() => { setLines((rows) => [...rows, { key: nextKey, description: "", amount: "", currency: "TRY" }]); setNextKey((k) => k + 1); }}>
                {t("common.addLine")}
              </Button>
            ) : null}
            {canPrint ? (
              <Button type="submit" variant="primary" disabled={mutation.pending}>
                {t("print.receipt.submit")}
              </Button>
            ) : null}
          </div>
        </form>
      </Section>
    </Page>
  );
}

export function ReceiptPage() {
  return (
    <ScreenGuard screen={SCREEN_RECEIPT}>
      <ReceiptContent />
    </ScreenGuard>
  );
}
