"use client";

import { useEffect, useState } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { SelectField, TextField } from "@/shared/ui/form";
import type { EmployeeLookupItem } from "../api/hrService";
import { useEmployeeLookup } from "../hooks/useHr";

interface Props {
  /** Seçili personelin kimliği (boş = seçilmedi). Kimlik ekranda gösterilmez. */
  readonly value: string;
  readonly onChange: (employeeId: string) => void;
  readonly label?: string;
  readonly required?: boolean;
  /** Süzgeçlerde "Tümü" seçeneği sunar. */
  readonly allowAll?: boolean;
}

const DEBOUNCE_MS = 250;

/** Personel seçimi: ad ya da sicil yazarak ara, listeden seç. Yalnız sicil no ve ad görünür. */
export function EmployeePicker({ value, onChange, label, required = false, allowAll = false }: Props) {
  const { t } = useI18n();
  const [typed, setTyped] = useState("");
  const [term, setTerm] = useState("");
  const [chosen, setChosen] = useState<EmployeeLookupItem | null>(null);
  const lookup = useEmployeeLookup(term);

  useEffect(() => {
    const handle = setTimeout(() => setTerm(typed.trim()), DEBOUNCE_MS);
    return () => clearTimeout(handle);
  }, [typed]);

  const found = lookup.data ?? [];
  const options = chosen && !found.some((e) => e.id === chosen.id) ? [chosen, ...found] : found;

  return (
    <>
      <TextField
        label={t("hr.employee.search")}
        value={typed}
        onChange={(e) => setTyped(e.target.value)}
        autoComplete="off"
        placeholder={t("hr.employee.searchHint")}
      />
      <SelectField
        label={label ?? t("hr.employee.pick")}
        value={value}
        required={required}
        onChange={(e) => {
          const id = e.target.value;
          setChosen(options.find((o) => o.id === id) ?? null);
          onChange(id);
        }}
      >
        <option value="">{allowAll ? t("common.all") : t("hr.employee.choose")}</option>
        {options.map((e) => (
          <option key={e.id} value={e.id}>
            {e.number} · {e.firstName} {e.lastName}
          </option>
        ))}
      </SelectField>
    </>
  );
}
