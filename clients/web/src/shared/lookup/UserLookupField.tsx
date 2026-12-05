"use client";

import { useState } from "react";
import type { Schemas } from "@/shared/api/client";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useT } from "@/shared/i18n/I18nProvider";
import { SelectField } from "@/shared/ui/form";

const PAGE = 50;

interface Props {
  readonly value: string;
  readonly onChange: (userId: string) => void;
  readonly label?: string;
  readonly required?: boolean;
}

/** Personel seçici: ad ya da personel koduyla ara (sunucuda sayfalı arama), sonuçtan seç; kullanıcı kimliği elle yazılmaz. Yalnız etkin kullanıcılar. */
export function UserLookupField({ value, onChange, label, required }: Props) {
  const t = useT();
  const [term, setTerm] = useState("");
  const q = term.trim();
  const [picked, setPicked] = useState<Schemas["UserLookupItem"] | null>(null);
  const results = useApiQuery(`lookup/users?q=${q}`, (api) =>
    api.data<Schemas["UserLookupPage"]>(api.client.GET("/api/v1/identity/users/lookup", { params: { query: { ...(q ? { q } : {}), take: PAGE } } })),
  );
  const items = results.data?.items ?? [];
  const options = picked && value === picked.userId && !items.some((u) => u.userId === picked.userId) ? [picked, ...items] : items;
  return (
    <>
      <label className="field">
        <span>{t("lookup.user.search")}</span>
        <input type="search" value={term} onChange={(e) => setTerm(e.target.value)} placeholder={t("lookup.user.placeholder")} autoComplete="off" />
      </label>
      <SelectField
        label={label ?? t("lookup.user.pick")}
        value={value}
        onChange={(e) => {
          setPicked(options.find((u) => u.userId === e.target.value) ?? null);
          onChange(e.target.value);
        }}
        required={required}
      >
        <option value="">{results.loading ? t("app.loading") : "—"}</option>
        {options.map((u) => (
          <option key={u.userId} value={u.userId}>
            {u.displayName} · {u.employeeCode}
          </option>
        ))}
      </SelectField>
      {results.data?.nextAfterId ? <p className="muted">{t("lookup.user.more")}</p> : null}
    </>
  );
}
