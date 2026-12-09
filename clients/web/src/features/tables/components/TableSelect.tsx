"use client";

import { useT } from "@/shared/i18n/I18nProvider";
import { SelectField } from "@/shared/ui/form";
import type { TableRow } from "../api/tableService";

/** Masa seçimi: kod, oyun ve para birimi gösterilir; değer masa kodudur (kimlik gösterilmez). */
export function TableSelect({ tables, value, onChange, onlyOpen = false }: { tables: readonly TableRow[] | undefined; value: string; onChange: (code: string) => void; onlyOpen?: boolean }) {
  const t = useT();
  return (
    <SelectField label={t("tbl.table")} value={value} onChange={(e) => onChange(e.target.value)} required>
      <option value="">—</option>
      {(tables ?? [])
        .filter((x) => x.isActive !== false && (!onlyOpen || x.isOpen))
        .map((x) => (
          <option key={x.tableId} value={x.code}>
            {x.code} · {x.gameType} · {x.currency}
          </option>
        ))}
    </SelectField>
  );
}
