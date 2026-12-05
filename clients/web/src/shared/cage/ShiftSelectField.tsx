"use client";

import { useEffect } from "react";
import { useMyShift } from "@/shared/cage/useMyShift";
import type { Schemas } from "@/shared/api/client";
import { formatDateTime } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { SelectField } from "@/shared/ui/form";

interface Props {
  readonly value: string;
  readonly onChange: (shiftId: string) => void;
}

/**
 * Vardiya seçici: kimlik elle yazılmaz; seçenek "terminal · açılış zamanı" adıyla gösterilir.
 * Sunucuda vardiya listesi ucu yok; oturumdaki kasiyerin açık vardiyası (GET /cage/shifts/mine) tek seçenektir.
 */
export function ShiftSelectField({ value, onChange }: Props) {
  const { t, locale } = useI18n();
  const mine = useMyShift();
  const summary = useApiQuery(mine.shiftId ? `cage/shifts/${mine.shiftId}` : null, (api) =>
    api.data<Schemas["ShiftSummary"]>(api.client.GET("/api/v1/cage/shifts/{shiftId}", { params: { path: { shiftId: mine.shiftId ?? "" } } })),
  );
  useEffect(() => {
    if (mine.shiftId && !value) onChange(mine.shiftId);
  }, [mine.shiftId, value, onChange]);
  const name = summary.data ? t("shift.mine", { terminal: summary.data.terminal, opened: formatDateTime(locale, summary.data.openedAt) }) : "…";
  return (
    <SelectField label={t("common.shift")} value={value} onChange={(e) => onChange(e.target.value)} required className="span-all">
      {mine.shiftId ? <option value={mine.shiftId}>{name}</option> : <option value="">{mine.loading ? t("app.loading") : t("shift.none")}</option>}
    </SelectField>
  );
}
