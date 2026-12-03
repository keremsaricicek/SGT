"use client";

import { useState } from "react";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useT } from "@/shared/i18n/I18nProvider";
import { SelectField } from "@/shared/ui/form";
import type { Schemas } from "@/shared/api/client";

const MIN_TERM = 2;

interface Props {
  readonly value: string;
  readonly onChange: (playerId: string) => void;
  readonly label?: string;
}

/** Oyuncu seçici: ad/numara/kart ile ara, sonuçtan seç (belge numarası sunucuda maskelenir; GUID elle yazılmaz). */
export function PlayerLookupField({ value, onChange, label }: Props) {
  const t = useT();
  const [term, setTerm] = useState("");
  const q = term.trim();
  const results = useApiQuery(q.length >= MIN_TERM ? `lookup/players?q=${q}` : null, (api) =>
    api.data<Schemas["PlayerSummary"][]>(api.client.GET("/api/v1/players", { params: { query: { q } } })),
  );
  return (
    <>
      <label className="field">
        <span>{t("lookup.player.search")}</span>
        <input type="search" value={term} onChange={(e) => setTerm(e.target.value)} placeholder={t("players.search.placeholder")} autoComplete="off" />
      </label>
      <SelectField label={label ?? t("lookup.player.pick")} value={value} onChange={(e) => onChange(e.target.value)} required>
        <option value="">{results.loading ? t("app.loading") : "—"}</option>
        {(results.data ?? []).map((p) => (
          <option key={p.playerId} value={p.playerId}>
            {p.playerNumber} · {p.lastName} {p.firstName}
          </option>
        ))}
      </SelectField>
    </>
  );
}
