"use client";

import Link from "next/link";
import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { routes } from "@/shared/navigation/routes";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHotelService } from "../api/hotelService";
import type { AvailabilityView, ReservationItem } from "../api/hotelService";
import { useRoomTypes, useReservations } from "../hooks/useHotel";
import { useApi } from "@/shared/api/ApiProvider";
import { SCREEN_RESERVATIONS } from "./screens";
import { GuestSearchField } from "./GuestSearchField";

export const RESERVATION_STATUSES = ["Requested", "Approved", "CheckedIn", "CheckedOut", "Cancelled", "NoShow", "Rejected"] as const;

/** Gece sayısı: çıkış tarihi giriş tarihinden sonra olmalıdır; aksi halde null. */
export function nightCount(arrival: string, departure: string): number | null {
  const a = Date.parse(`${arrival}T00:00:00Z`);
  const d = Date.parse(`${departure}T00:00:00Z`);
  if (!Number.isFinite(a) || !Number.isFinite(d) || d <= a) return null;
  return Math.round((d - a) / 86_400_000);
}

function NewReservationForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const types = useRoomTypes();
  const [roomTypeId, setRoomTypeId] = useState("");
  const [arrival, setArrival] = useState("");
  const [departure, setDeparture] = useState("");
  const [adults, setAdults] = useState("1");
  const [guestId, setGuestId] = useState<string | null>(null);
  const [availability, setAvailability] = useState<AvailabilityView | null>(null);
  const [checkError, setCheckError] = useState<unknown>(null);
  const runner = useApi();
  const reservationId = useRequestId(JSON.stringify([roomTypeId, arrival, departure, adults, guestId]));
  const nights = nightCount(arrival, departure);

  const check = async () => {
    if (!roomTypeId || nights === null) return;
    setCheckError(null);
    try {
      const result = await runner.run((api) => createHotelService(api).availability(roomTypeId, arrival, departure));
      setAvailability(result);
    } catch (error: unknown) {
      setAvailability(null);
      setCheckError(error);
    }
  };

  return (
    <OperationForm
      submitLabel={t("hotel.reservation.create")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        roomTypeId && nights !== null && Number(adults) > 0
          ? (api) =>
              createHotelService(api).createReservation({ reservationId, roomTypeId, arrival, departure, adults: Number(adults), guestId, reasonCode })
          : null
      }
    >
      <SelectField label={t("hotel.roomType")} value={roomTypeId} onChange={(e) => setRoomTypeId(e.target.value)} required>
        <option value="">{t("common.select")}</option>
        {(types.data ?? []).map((rt) => (
          <option key={rt.id} value={rt.id}>{rt.code} · {rt.name}</option>
        ))}
      </SelectField>
      <TextField label={t("hotel.reservation.arrival")} type="date" value={arrival} onChange={(e) => setArrival(e.target.value)} required />
      <TextField label={t("hotel.reservation.departure")} type="date" value={departure} onChange={(e) => setDeparture(e.target.value)} required />
      <TextField label={t("hotel.reservation.adults")} inputMode="numeric" value={adults} onChange={(e) => setAdults(e.target.value)} required />
      <p className="span-all muted">
        {nights !== null ? t("hotel.reservation.nights", { count: nights }) : t("hotel.reservation.badDates")}
        {availability ? ` · ${t("hotel.reservation.free", { count: availability.minFree })}` : ""}
      </p>
      <div className="span-all">
        <Button size="small" icon="search" onClick={() => void check()} disabled={!roomTypeId || nights === null}>
          {t("hotel.reservation.checkAvailability")}
        </Button>
      </div>
      <GuestSearchField value={guestId} onChange={setGuestId} />
      <ProblemAlert error={checkError} />
    </OperationForm>
  );
}

function ReservationsContent() {
  const { t, locale } = useI18n();
  const types = useRoomTypes();
  const [status, setStatus] = useState("");
  const [roomTypeId, setRoomTypeId] = useState("");
  const [arrivalFrom, setArrivalFrom] = useState("");
  const [arrivalTo, setArrivalTo] = useState("");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useReservations({ status: status || undefined, roomTypeId: roomTypeId || undefined, arrivalFrom: arrivalFrom || undefined, arrivalTo: arrivalTo || undefined }, token);
  const typeCode = (id: string) => types.data?.find((x) => x.id === id)?.code ?? id.slice(0, 8);

  return (
    <Page
      title={t("screen.hotel.reservations")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_RESERVATIONS} action="create">
            <Button size="small" icon="add" onClick={() => setOpen(true)} disabled={!types.data?.length}>{t("hotel.reservation.new")}</Button>
          </Can>
          <Button size="small" icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? types.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {RESERVATION_STATUSES.map((s) => (
              <option key={s} value={s}>{label(t, `status.${s}`)}</option>
            ))}
          </SelectField>
          <SelectField label={t("hotel.roomType")} value={roomTypeId} onChange={(e) => setRoomTypeId(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {(types.data ?? []).map((rt) => (
              <option key={rt.id} value={rt.id}>{rt.code}</option>
            ))}
          </SelectField>
          <TextField label={`${t("hotel.reservation.arrival")} · ${t("common.from")}`} type="date" value={arrivalFrom} onChange={(e) => setArrivalFrom(e.target.value)} />
          <TextField label={`${t("hotel.reservation.arrival")} · ${t("common.to")}`} type="date" value={arrivalTo} onChange={(e) => setArrivalTo(e.target.value)} />
        </div>
        <DataGrid<ReservationItem>
          label={t("screen.hotel.reservations")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "arrival", header: t("hotel.reservation.arrival"), cell: (x) => formatDate(locale, x.arrival) },
            { key: "departure", header: t("hotel.reservation.departure"), cell: (x) => formatDate(locale, x.departure) },
            { key: "nights", header: t("hotel.reservation.nightsCol"), align: "end", cell: (x) => x.nights },
            { key: "type", header: t("hotel.roomType"), cell: (x) => typeCode(x.roomTypeId) },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => <Link className="btn small" href={routes.hotelReservation(x.id)}>{t("common.details")}</Link>,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("hotel.reservation.new")} onClose={() => setOpen(false)}>
        <NewReservationForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); setToken((n) => n + 1); }} />
      </OperationDialog>
    </Page>
  );
}

export function ReservationsPage() {
  return (
    <ScreenGuard screen={SCREEN_RESERVATIONS}>
      <ReservationsContent />
    </ScreenGuard>
  );
}
