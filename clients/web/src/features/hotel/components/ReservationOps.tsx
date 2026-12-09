"use client";

import Link from "next/link";
import { useState } from "react";
import { parsePositiveAmount } from "@/shared/format/decimal";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { routes } from "@/shared/navigation/routes";
import { SelectField, TextField } from "@/shared/ui/form";
import { AmountField } from "@/shared/ui/MoneyFields";
import { OperationForm } from "@/shared/ui/OperationForm";
import { createHotelService } from "../api/hotelService";
import type { ReservationView } from "../api/hotelService";
import { createHotelFrontOfficeService, DEPARTURE_FEE_TYPES, GUARANTEE_KINDS } from "../api/hotelFrontOfficeService";
import { useRatePlans, useRoomTypes, useRooms } from "../hooks/useHotel";
import type { DialogContext } from "./DialogButton";
import { parseNonNegativeAmount } from "./amounts";
import { GuestSearchField } from "./GuestSearchField";
import { nightCount } from "./ReservationsPage";

/** Her işlem formu kendi durumunu tutar; pencere açılınca kurulur ve kapanınca sıfırlanır. */
interface OpProps {
  readonly reservation: ReservationView;
  readonly ctx: DialogContext;
}

function finish(ctx: DialogContext) {
  ctx.close();
  ctx.changed();
}

export function CheckInForm({ reservation, ctx }: OpProps) {
  const { t } = useI18n();
  const rooms = useRooms(reservation.roomTypeId);
  const [roomId, setRoomId] = useState("");
  return (
    <OperationForm
      submitLabel={t("hotel.frontdesk.checkIn")}
      onCancel={ctx.close}
      onDone={() => finish(ctx)}
      build={(reasonCode) => (roomId ? (api) => createHotelService(api).checkIn(reservation.id, roomId, reasonCode) : null)}
    >
      <SelectField label={t("hotel.room")} value={roomId} onChange={(e) => setRoomId(e.target.value)} required>
        <option value="">{t("common.select")}</option>
        {(rooms.data ?? [])
          .filter((r) => r.status === "Clean" || r.status === "Inspected")
          .map((r) => (
            <option key={r.id} value={r.id}>{r.number} · {label(t, `status.${r.status}`)}</option>
          ))}
      </SelectField>
    </OperationForm>
  );
}

export function AssignGuestForm({ reservation, ctx }: OpProps) {
  const { t } = useI18n();
  const [guestId, setGuestId] = useState<string | null>(reservation.guestId);
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={ctx.close}
      onDone={() => finish(ctx)}
      build={(reasonCode) => (guestId ? (api) => createHotelService(api).assignGuest(reservation.id, guestId, reasonCode) : null)}
    >
      <GuestSearchField value={guestId} onChange={setGuestId} />
    </OperationForm>
  );
}

export function GuaranteeForm({ reservation, ctx }: OpProps) {
  const { t } = useI18n();
  const [kind, setKind] = useState<string>("None");
  const [deposit, setDeposit] = useState("0");
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={ctx.close}
      onDone={() => finish(ctx)}
      build={(reasonCode) => {
        const amount = parseNonNegativeAmount(deposit);
        return amount === null ? null : (api) => createHotelFrontOfficeService(api).guarantee(reservation.id, { kind, depositAmount: amount, reasonCode });
      }}
    >
      <SelectField label={t("hotel.guarantee.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {GUARANTEE_KINDS.map((k) => (
          <option key={k} value={k}>{label(t, `hotel.guarantee.${k}`)}</option>
        ))}
      </SelectField>
      <AmountField label={t("hotel.guarantee.amount")} value={deposit} onChange={setDeposit} />
    </OperationForm>
  );
}

/** Değiştirme yeni bir rezervasyon kaydı açar; sonuç bağlantısı pencerede kalır (pencere kapanmaz). */
export function ModifyForm({ reservation, ctx }: OpProps) {
  const { t } = useI18n();
  const types = useRoomTypes();
  const [roomTypeId, setRoomTypeId] = useState(reservation.roomTypeId);
  const [arrival, setArrival] = useState(reservation.arrival);
  const [departure, setDeparture] = useState(reservation.departure);
  const [adults, setAdults] = useState(String(reservation.adults));
  const [ratePlanId, setRatePlanId] = useState(reservation.ratePlanId ?? "");
  const [createdId, setCreatedId] = useState<string | null>(null);
  const plans = useRatePlans(roomTypeId || undefined);
  const newReservationId = useRequestId(JSON.stringify([roomTypeId, arrival, departure, adults, ratePlanId]));
  const nights = nightCount(arrival, departure);
  return (
    <>
      <OperationForm
        submitLabel={t("hotel.reservation.modify")}
        onCancel={ctx.close}
        onDone={(result) => {
          setCreatedId(typeof result === "string" ? result : null);
          ctx.changed();
        }}
        build={(reasonCode) =>
          roomTypeId && nights !== null && Number(adults) > 0
            ? (api) =>
                createHotelFrontOfficeService(api).modify(reservation.id, {
                  newReservationId,
                  roomTypeId,
                  arrival,
                  departure,
                  adults: Number(adults),
                  ratePlanId: ratePlanId || null,
                  reasonCode,
                })
            : null
        }
      >
        <SelectField label={t("hotel.roomType")} value={roomTypeId} onChange={(e) => { setRoomTypeId(e.target.value); setRatePlanId(""); }} required>
          {(types.data ?? []).map((rt) => (
            <option key={rt.id} value={rt.id}>{rt.code} · {rt.name}</option>
          ))}
        </SelectField>
        <SelectField label={t("hotel.ratePlan")} value={ratePlanId} onChange={(e) => setRatePlanId(e.target.value)} disabled={!roomTypeId}>
          <option value="">{t("hotel.ratePlan.standard")}</option>
          {(plans.data ?? []).filter((p) => p.active).map((p) => (
            <option key={p.id} value={p.id}>{p.code} · {p.name}</option>
          ))}
        </SelectField>
        <TextField label={t("hotel.reservation.arrival")} type="date" value={arrival} onChange={(e) => setArrival(e.target.value)} required />
        <TextField label={t("hotel.reservation.departure")} type="date" value={departure} onChange={(e) => setDeparture(e.target.value)} required />
        <TextField label={t("hotel.reservation.adults")} inputMode="numeric" value={adults} onChange={(e) => setAdults(e.target.value)} required />
        <p className="span-all muted">{nights !== null ? t("hotel.reservation.nights", { count: nights }) : t("hotel.reservation.badDates")}</p>
      </OperationForm>
      {createdId ? (
        <p className="row-actions">
          <span>{t("hotel.reservation.modified")}</span>
          <Link className="btn small primary" href={routes.hotelReservation(createdId)}>{t("hotel.reservation.openNew")}</Link>
        </p>
      ) : null}
    </>
  );
}

export function MoveRoomForm({ reservation, ctx }: OpProps) {
  const { t } = useI18n();
  const rooms = useRooms();
  const [toRoomId, setToRoomId] = useState("");
  const [upgrade, setUpgrade] = useState(false);
  const [extra, setExtra] = useState("0");
  const extraEntryId = useRequestId(JSON.stringify([toRoomId, upgrade, extra]));
  const candidates = (rooms.data ?? []).filter((r) => r.active && r.id !== reservation.roomId && r.status !== "OutOfOrder");
  return (
    <OperationForm
      submitLabel={t("hotel.reservation.moveRoom")}
      onCancel={ctx.close}
      onDone={() => finish(ctx)}
      build={(reasonCode) => {
        const amount = parseNonNegativeAmount(extra);
        if (!toRoomId || amount === null) return null;
        const charged = Number(amount) > 0;
        return (api) =>
          createHotelFrontOfficeService(api).moveRoom(reservation.id, {
            toRoomId,
            upgrade,
            extraCharge: amount,
            extraChargeEntryId: charged ? extraEntryId : null,
            reasonCode,
          });
      }}
    >
      <SelectField label={t("hotel.reservation.newRoom")} value={toRoomId} onChange={(e) => setToRoomId(e.target.value)} required>
        <option value="">{t("common.select")}</option>
        {candidates.map((r) => (
          <option key={r.id} value={r.id}>{r.number} · {label(t, `status.${r.status}`)}</option>
        ))}
      </SelectField>
      <label className="field">
        <span>{t("hotel.reservation.upgrade")}</span>
        <input type="checkbox" checked={upgrade} onChange={(e) => setUpgrade(e.target.checked)} />
      </label>
      <AmountField label={t("hotel.reservation.upgradeCharge")} value={extra} onChange={setExtra} />
    </OperationForm>
  );
}

export function DepartureFeeForm({ reservation, ctx }: OpProps) {
  const { t } = useI18n();
  const [type, setType] = useState<string>("Early");
  const [amount, setAmount] = useState("");
  const entryId = useRequestId(JSON.stringify([type, amount]));
  return (
    <OperationForm
      submitLabel={t("hotel.reservation.departureFee")}
      onCancel={ctx.close}
      onDone={() => finish(ctx)}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        return value === null ? null : (api) => createHotelFrontOfficeService(api).departureFee(reservation.id, { entryId, type, amount: value, reasonCode });
      }}
    >
      <SelectField label={t("hotel.departureFee.type")} value={type} onChange={(e) => setType(e.target.value)} required>
        {DEPARTURE_FEE_TYPES.map((d) => (
          <option key={d} value={d}>{label(t, `hotel.departureFee.${d}`)}</option>
        ))}
      </SelectField>
      <AmountField value={amount} onChange={setAmount} />
    </OperationForm>
  );
}

export function IssueKeyForm({ reservation, ctx }: OpProps) {
  const { t } = useI18n();
  const keyId = useRequestId("room-key");
  return (
    <OperationForm
      submitLabel={t("hotel.key.issue")}
      onCancel={ctx.close}
      onDone={() => finish(ctx)}
      build={(reasonCode) => (api) => createHotelFrontOfficeService(api).issueKey(reservation.id, { keyId, reasonCode })}
    >
      <p className="span-all muted">{t("hotel.key.hint")}</p>
    </OperationForm>
  );
}

