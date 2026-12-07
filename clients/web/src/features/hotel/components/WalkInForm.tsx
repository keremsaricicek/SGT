"use client";

import { useState } from "react";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { SelectField, TextField } from "@/shared/ui/form";
import { OperationForm } from "@/shared/ui/OperationForm";
import { createHotelFrontOfficeService } from "../api/hotelFrontOfficeService";
import { useRatePlans, useRoomTypes, useRooms } from "../hooks/useHotel";
import type { DialogContext } from "./DialogButton";
import { GuestSearchField } from "./GuestSearchField";

/** Walk-in: bugün gelen, rezervasyonsuz misafir; oda seçilir, rezervasyon açılır ve giriş aynı işlemde yapılır. */
export function WalkInForm({ ctx }: { ctx: DialogContext }) {
  const { t } = useI18n();
  const types = useRoomTypes();
  const [roomTypeId, setRoomTypeId] = useState("");
  const [roomId, setRoomId] = useState("");
  const [guestId, setGuestId] = useState<string | null>(null);
  const [nights, setNights] = useState("1");
  const [adults, setAdults] = useState("1");
  const [ratePlanId, setRatePlanId] = useState("");
  const rooms = useRooms(roomTypeId || undefined);
  const plans = useRatePlans(roomTypeId || undefined);
  const reservationId = useRequestId(JSON.stringify([roomId, guestId, nights, adults, ratePlanId]));
  const nightCount = Number(nights);
  const adultCount = Number(adults);
  const freeRooms = (rooms.data ?? []).filter((r) => r.active && (r.status === "Clean" || r.status === "Inspected"));
  return (
    <OperationForm
      submitLabel={t("hotel.walkIn.create")}
      onCancel={ctx.close}
      onDone={() => {
        ctx.close();
        ctx.changed();
      }}
      build={(reasonCode) =>
        roomId && guestId && Number.isInteger(nightCount) && nightCount > 0 && Number.isInteger(adultCount) && adultCount > 0
          ? (api) =>
              createHotelFrontOfficeService(api).walkIn({
                reservationId,
                roomId,
                guestId,
                nights: nightCount,
                adults: adultCount,
                ratePlanId: ratePlanId || null,
                reasonCode,
              })
          : null
      }
    >
      <SelectField label={t("hotel.roomType")} value={roomTypeId} onChange={(e) => { setRoomTypeId(e.target.value); setRoomId(""); setRatePlanId(""); }} required>
        <option value="">{t("common.select")}</option>
        {(types.data ?? []).map((rt) => (
          <option key={rt.id} value={rt.id}>{rt.code} · {rt.name}</option>
        ))}
      </SelectField>
      <SelectField label={t("hotel.room")} value={roomId} onChange={(e) => setRoomId(e.target.value)} required disabled={!roomTypeId}>
        <option value="">{t("common.select")}</option>
        {freeRooms.map((r) => (
          <option key={r.id} value={r.id}>{r.number} · {label(t, `status.${r.status}`)}</option>
        ))}
      </SelectField>
      <SelectField label={t("hotel.ratePlan")} value={ratePlanId} onChange={(e) => setRatePlanId(e.target.value)} disabled={!roomTypeId}>
        <option value="">{t("hotel.ratePlan.standard")}</option>
        {(plans.data ?? []).filter((p) => p.active).map((p) => (
          <option key={p.id} value={p.id}>{p.code} · {p.name}</option>
        ))}
      </SelectField>
      <TextField label={t("hotel.walkIn.nights")} inputMode="numeric" value={nights} onChange={(e) => setNights(e.target.value)} required />
      <TextField label={t("hotel.reservation.adults")} inputMode="numeric" value={adults} onChange={(e) => setAdults(e.target.value)} required />
      <div className="span-all">
        <GuestSearchField value={guestId} onChange={setGuestId} />
      </div>
    </OperationForm>
  );
}
