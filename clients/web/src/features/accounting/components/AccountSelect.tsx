"use client";

import { useT } from "@/shared/i18n/I18nProvider";
import { SelectField } from "@/shared/ui/form";
import type { Account } from "../api/types";

interface Props {
  readonly label: string;
  readonly value: string;
  readonly onChange: (code: string) => void;
  readonly accounts: readonly Account[];
  readonly loading?: boolean;
  readonly required?: boolean;
  /** Boş seçenek (filtre için "tümü"). */
  readonly emptyLabel?: string;
}

/** Hesap seçici: "kod · ad". Hesap kodu elle yazılmaz; yalnızca planda tanımlı aktif hesaplar seçilir. */
export function AccountSelect({ label, value, onChange, accounts, loading, required, emptyLabel }: Props) {
  const t = useT();
  return (
    <SelectField label={label} value={value} onChange={(e) => onChange(e.target.value)} required={required}>
      <option value="">{loading ? t("app.loading") : (emptyLabel ?? "—")}</option>
      {accounts.map((a) => (
        <option key={a.code} value={a.code}>
          {a.code} · {a.name}
        </option>
      ))}
    </SelectField>
  );
}
