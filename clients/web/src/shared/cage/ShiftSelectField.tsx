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
 * Seçenekler açık vardiyalar listesidir (GET /cage/shifts); oturumdaki kasiyerin kendi açık vardiyası varsa başta seçili gelir.
 */
export function ShiftSelectField({ value, onChange }: Props) {
  const { t, locale } = useI18n();
  const mine = useMyShift();
  const list = useApiQuery("cage/shifts#open", (api) =>
    api.data<Schemas["ShiftListPage"]>(api.client.GET("/api/v1/cage/shifts", { params: { query: { status: "open", take: 100 } } })),
  );
  const shifts = list.data?.items ?? [];
  useEffect(() => {
    if (!value && mine.shiftId) onChange(mine.shiftId);
  }, [mine.shiftId, value, onChange]);
  const loading = list.loading || mine.loading;
  return (
    <SelectField label={t("common.shift")} value={value} onChange={(e) => onChange(e.target.value)} required className="span-all">
      {shifts.length === 0 ? <option value="">{loading ? t("app.loading") : t("shift.none")}</option> : null}
      {shifts.length > 0 && !value ? <option value="">—</option> : null}
      {shifts.map((s) => (
        <option key={s.shiftId} value={s.shiftId}>
          {t("shift.mine", { terminal: s.terminal, opened: formatDateTime(locale, s.openedAt) })}
        </option>
      ))}
    </SelectField>
  );
}
