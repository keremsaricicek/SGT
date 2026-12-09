"use client";

import { formatDate, formatDateTime } from "@/shared/format/format";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { SelectField } from "@/shared/ui/form";
import { useFolio, useReservations, useRoomTypes } from "../hooks/useHotel";

/** Folyo kimliği = rezervasyon kimliği (sunucu kuralı); tahsilat ve makbuz kalemleri bu seçiciyle bulunur. */
export const PAYMENT_KINDS: readonly string[] = ["Cash", "Card", "BankTransfer"];

/** Rezervasyon seçici: giriş/çıkış, oda tipi kodu ve durum ile gösterilir; kimlik gösterilmez. */
export function ReservationField({ value, onChange, label: caption }: { value: string; onChange: (id: string) => void; label?: string }) {
  const { t, locale } = useI18n();
  const types = useRoomTypes();
  const list = useReservations({}, 0);
  const typeCode = (id: string) => types.data?.find((x) => x.id === id)?.code ?? "—";
  return (
    <SelectField label={caption ?? t("hotel.reservation")} value={value} onChange={(e) => onChange(e.target.value)} required>
      <option value="">{t("common.select")}</option>
      {(list.items ?? []).map((r) => (
        <option key={r.id} value={r.id}>
          {formatDate(locale, r.arrival)} – {formatDate(locale, r.departure)} · {typeCode(r.roomTypeId)} · {label(t, `status.${r.status}`)}
        </option>
      ))}
    </SelectField>
  );
}

/** Rezervasyonun folyosundaki tahsilat kalemleri (nakit, kart, havale); makbuz bunlardan kesilir. */
export function PaymentEntryField({ reservationId, value, onChange }: { reservationId: string; value: string; onChange: (id: string) => void }) {
  const { t, locale } = useI18n();
  const folio = useFolio(reservationId);
  const payments = (folio.data?.entries ?? []).filter((e) => PAYMENT_KINDS.includes(e.kind) && e.direction === "Credit" && !e.reversesEntryId);
  return (
    <SelectField label={t("hotel.receipt.payment")} value={value} onChange={(e) => onChange(e.target.value)} required>
      <option value="">{t("common.select")}</option>
      {payments.map((e) => (
        <option key={e.id} value={e.id}>
          {formatDateTime(locale, e.at)} · {label(t, `hotel.folio.method.${e.kind}`)} · {e.amount}
        </option>
      ))}
    </SelectField>
  );
}
