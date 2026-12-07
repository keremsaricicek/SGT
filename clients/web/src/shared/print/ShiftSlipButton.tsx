"use client";

import { useState } from "react";
import { Can } from "@/shared/access/AccessProvider";
import { useApiMutation } from "@/shared/hooks/useApiMutation";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { SelectField } from "@/shared/ui/form";
import { Dialog } from "@/shared/ui/Dialog";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createPrintService, downloadPdf } from "./printService";
import type { PrintLang } from "./printService";
import { SCREEN_SHIFT } from "./screens";

/** Vardiya fişi (PDF) düğmesi: dil seçilir, fiş yeni bir pencerede değil indirme olarak alınır. */
export function ShiftSlipButton({ shiftId }: { shiftId: string | null }) {
  const { t, locale } = useI18n();
  const [open, setOpen] = useState(false);
  const [lang, setLang] = useState<PrintLang>(locale);
  const mutation = useApiMutation(
    (api, input: { shiftId: string; lang: PrintLang }) => createPrintService(api).shiftSlip(input.shiftId, input.lang),
    (blob, input) => {
      downloadPdf(blob, `vardiya-fisi-${input.lang}`);
      setOpen(false);
    },
  );
  if (!shiftId) return null;
  return (
    <Can screen={SCREEN_SHIFT} action="print">
      <Button icon="receipt" onClick={() => { mutation.reset(); setOpen(true); }}>
        {t("print.slip")}
      </Button>
      <Dialog open={open} title={t("print.slip.title")} onClose={() => setOpen(false)}>
        <div className="action-form">
          <p className="hint">{t("print.slip.hint")}</p>
          <SelectField label={t("print.lang")} value={lang} onChange={(e) => setLang(e.target.value as PrintLang)}>
            <option value="tr">{t("print.lang.tr")}</option>
            <option value="en">{t("print.lang.en")}</option>
          </SelectField>
          <div className="form-actions">
            <Button variant="primary" disabled={mutation.pending} onClick={() => void mutation.run({ shiftId, lang })}>
              {t("print.download")}
            </Button>
            <Button onClick={() => setOpen(false)}>{t("common.cancel")}</Button>
          </div>
          <ProblemAlert error={mutation.error} />
        </div>
      </Dialog>
    </Can>
  );
}
