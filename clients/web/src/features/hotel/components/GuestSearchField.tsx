"use client";

import { useState } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { SelectField, TextField } from "@/shared/ui/form";
import { useGuests } from "../hooks/useHotel";

/** Misafir seçici: en az iki karakterle arar; boş seçim (null) misafirsiz rezervasyon demektir. */
export function GuestSearchField({ value, onChange }: { value: string | null; onChange: (guestId: string | null) => void }) {
  const { t } = useI18n();
  const [term, setTerm] = useState("");
  const guests = useGuests(term);
  return (
    <>
      <TextField label={t("hotel.guest.search")} value={term} onChange={(e) => setTerm(e.target.value)} autoComplete="off" />
      <SelectField label={t("hotel.guest")} value={value ?? ""} onChange={(e) => onChange(e.target.value || null)}>
        <option value="">{t("hotel.guest.none")}</option>
        {(guests.data?.items ?? []).map((g) => (
          <option key={g.id} value={g.id}>
            {g.firstName} {g.lastName} · {g.documentLast4}
          </option>
        ))}
      </SelectField>
    </>
  );
}
