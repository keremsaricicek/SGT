"use client";

import { useState } from "react";
import { CURRENCIES, parsePositiveAmount } from "@/shared/format/decimal";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { SelectField, TextField } from "@/shared/ui/form";
import { AmountField } from "@/shared/ui/MoneyFields";
import { OperationForm } from "@/shared/ui/OperationForm";
import { createHotelFrontOfficeService, GROUP_PAYMENT_METHODS } from "../api/hotelFrontOfficeService";
import type { GroupBlockView } from "../api/hotelFrontOfficeService";
import { useFolio, useRoomTypes } from "../hooks/useHotel";
import type { DialogContext } from "./DialogButton";
import { GuestSearchField } from "./GuestSearchField";
import { ReservationField } from "./HotelPickers";
import { nightCount } from "./ReservationsPage";

interface LineDraft {
  readonly key: number;
  readonly roomTypeId: string;
  readonly rooms: string;
  readonly nightlyRate: string;
}

let lineKey = 0;
const newLine = (): LineDraft => ({ key: ++lineKey, roomTypeId: "", rooms: "1", nightlyRate: "" });

/** Blok tanımı: kod, ad, tarihler, kesim tarihi, para birimi ve oda tipi satırları. */
export function DefineGroupBlockForm({ ctx }: { ctx: DialogContext }) {
  const { t } = useI18n();
  const types = useRoomTypes();
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [arrival, setArrival] = useState("");
  const [departure, setDeparture] = useState("");
  const [cutOff, setCutOff] = useState("");
  const [currency, setCurrency] = useState<string>("TRY");
  const [lines, setLines] = useState<LineDraft[]>([newLine()]);
  const blockId = useRequestId(JSON.stringify([code, name, arrival, departure, cutOff, currency, lines]));
  const nights = nightCount(arrival, departure);
  const updateLine = (key: number, patch: Partial<LineDraft>) => setLines((prev) => prev.map((x) => (x.key === key ? { ...x, ...patch } : x)));

  return (
    <OperationForm
      submitLabel={t("hotel.group.define")}
      onCancel={ctx.close}
      onDone={() => {
        ctx.close();
        ctx.changed();
      }}
      build={(reasonCode) => {
        if (!code.trim() || !name.trim() || nights === null || !cutOff || lines.length === 0) return null;
        const parsed = lines.map((l) => ({ roomTypeId: l.roomTypeId, rooms: Number(l.rooms), nightlyRate: parsePositiveAmount(l.nightlyRate) }));
        if (parsed.some((l) => !l.roomTypeId || !Number.isInteger(l.rooms) || l.rooms <= 0 || l.nightlyRate === null)) return null;
        return (api) =>
          createHotelFrontOfficeService(api).defineGroupBlock({
            blockId,
            code: code.trim(),
            name: name.trim(),
            arrival,
            departure,
            cutOffDate: cutOff,
            currency,
            lines: parsed.map((l) => ({ roomTypeId: l.roomTypeId, rooms: l.rooms, nightlyRate: l.nightlyRate as string })),
            reasonCode,
          });
      }}
    >
      <TextField label={t("hotel.group.code")} value={code} onChange={(e) => setCode(e.target.value)} required />
      <TextField label={t("common.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <TextField label={t("hotel.reservation.arrival")} type="date" value={arrival} onChange={(e) => setArrival(e.target.value)} required />
      <TextField label={t("hotel.reservation.departure")} type="date" value={departure} onChange={(e) => setDeparture(e.target.value)} required />
      <TextField label={t("hotel.group.cutOff")} type="date" value={cutOff} onChange={(e) => setCutOff(e.target.value)} required />
      <SelectField label={t("common.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)} required>
        {CURRENCIES.map((c) => (
          <option key={c}>{c}</option>
        ))}
      </SelectField>
      <p className="span-all muted">{nights !== null ? t("hotel.reservation.nights", { count: nights }) : t("hotel.reservation.badDates")}</p>
      {lines.map((line) => (
        <div key={line.key} className="span-all grid-filter">
          <SelectField label={t("hotel.roomType")} value={line.roomTypeId} onChange={(e) => updateLine(line.key, { roomTypeId: e.target.value })} required>
            <option value="">{t("common.select")}</option>
            {(types.data ?? []).map((rt) => (
              <option key={rt.id} value={rt.id}>{rt.code} · {rt.name}</option>
            ))}
          </SelectField>
          <TextField label={t("hotel.group.rooms")} inputMode="numeric" value={line.rooms} onChange={(e) => updateLine(line.key, { rooms: e.target.value })} required />
          <TextField label={t("hotel.group.nightlyRate")} inputMode="decimal" value={line.nightlyRate} onChange={(e) => updateLine(line.key, { nightlyRate: e.target.value })} required />
          <Button size="small" onClick={() => setLines((prev) => prev.filter((x) => x.key !== line.key))} disabled={lines.length === 1}>
            {t("hotel.group.removeLine")}
          </Button>
        </div>
      ))}
      <div className="span-all">
        <Button size="small" icon="add" onClick={() => setLines((prev) => [...prev, newLine()])}>{t("hotel.group.addLine")}</Button>
      </div>
    </OperationForm>
  );
}

/** Blok odasına konaklama ekler: rezervasyon blok tarihleriyle ve blok fiyatıyla açılır. */
export function PickupForm({ block, ctx }: { block: GroupBlockView; ctx: DialogContext }) {
  const { t } = useI18n();
  const types = useRoomTypes();
  const [roomTypeId, setRoomTypeId] = useState("");
  const [adults, setAdults] = useState("1");
  const [guestId, setGuestId] = useState<string | null>(null);
  const reservationId = useRequestId(JSON.stringify([roomTypeId, adults, guestId]));
  const typeIds = new Set(block.lines.map((l) => l.roomTypeId));
  return (
    <OperationForm
      submitLabel={t("hotel.group.pickup")}
      onCancel={ctx.close}
      onDone={() => {
        ctx.close();
        ctx.changed();
      }}
      build={(reasonCode) =>
        roomTypeId && Number(adults) > 0
          ? (api) =>
              createHotelFrontOfficeService(api).pickupRoom(block.id, {
                reservationId,
                roomTypeId,
                adults: Number(adults),
                guestId,
                reasonCode,
              })
          : null
      }
    >
      <SelectField label={t("hotel.roomType")} value={roomTypeId} onChange={(e) => setRoomTypeId(e.target.value)} required>
        <option value="">{t("common.select")}</option>
        {(types.data ?? []).filter((rt) => typeIds.has(rt.id)).map((rt) => (
          <option key={rt.id} value={rt.id}>{rt.code} · {rt.name}</option>
        ))}
      </SelectField>
      <TextField label={t("hotel.reservation.adults")} inputMode="numeric" value={adults} onChange={(e) => setAdults(e.target.value)} required />
      <GuestSearchField value={guestId} onChange={setGuestId} />
    </OperationForm>
  );
}

/** Misafir konaklamasındaki bir masraf kalemini ana (grup) folyoya aktarır. Kalem kimliği seçimle bulunur. */
export function TransferForm({ block, ctx }: { block: GroupBlockView; ctx: DialogContext }) {
  const { t, locale } = useI18n();
  const [reservationId, setReservationId] = useState("");
  const [entryId, setEntryId] = useState("");
  const folio = useFolio(reservationId);
  const transferId = useRequestId(JSON.stringify([reservationId, entryId]));
  const entries = (folio.data?.entries ?? []).filter((e) => e.direction === "Debit" && !e.reversesEntryId);
  return (
    <OperationForm
      submitLabel={t("hotel.group.transfer")}
      onCancel={ctx.close}
      onDone={() => {
        ctx.close();
        ctx.changed();
      }}
      build={(reasonCode) =>
        reservationId && entryId
          ? (api) => createHotelFrontOfficeService(api).transferToMaster(block.id, { reservationId, entryId, transferId, folioId: null, reasonCode })
          : null
      }
    >
      <ReservationField value={reservationId} onChange={(id) => { setReservationId(id); setEntryId(""); }} />
      <SelectField label={t("hotel.folio.entry")} value={entryId} onChange={(e) => setEntryId(e.target.value)} required disabled={!reservationId}>
        <option value="">{t("common.select")}</option>
        {entries.map((e) => (
          <option key={e.id} value={e.id}>
            {label(t, `hotel.folio.kind.${e.kind}`)} · {e.amount} {folio.data?.currency ?? ""} · {formatDateTime(locale, e.at)}
          </option>
        ))}
      </SelectField>
    </OperationForm>
  );
}

/** Grup ana folyosuna tahsilat (nakit, kart, havale). Depozito tahsilatı ana folyo bakiyesini aşabilir. */
export function GroupPaymentForm({ block, ctx }: { block: GroupBlockView; ctx: DialogContext }) {
  const { t } = useI18n();
  const [method, setMethod] = useState<string>("Cash");
  const [amount, setAmount] = useState("");
  const [isDeposit, setIsDeposit] = useState(false);
  const paymentId = useRequestId(JSON.stringify([method, amount, isDeposit]));
  return (
    <OperationForm
      submitLabel={t("hotel.group.pay")}
      onCancel={ctx.close}
      onDone={() => {
        ctx.close();
        ctx.changed();
      }}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        return value === null ? null : (api) => createHotelFrontOfficeService(api).takeGroupPayment(block.id, { paymentId, method, amount: value, isDeposit, reasonCode });
      }}
    >
      <SelectField label={t("hotel.folio.method")} value={method} onChange={(e) => setMethod(e.target.value)} required>
        {GROUP_PAYMENT_METHODS.map((m) => (
          <option key={m} value={m}>{label(t, `hotel.folio.method.${m}`)}</option>
        ))}
      </SelectField>
      <AmountField value={amount} onChange={setAmount} />
      <label className="field">
        <span>{t("hotel.folio.isDeposit")}</span>
        <input type="checkbox" checked={isDeposit} onChange={(e) => setIsDeposit(e.target.checked)} />
      </label>
    </OperationForm>
  );
}

