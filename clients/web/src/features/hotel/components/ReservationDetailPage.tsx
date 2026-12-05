"use client";

import { useState } from "react";
import type { ReactNode } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { PlayerLink } from "@/shared/cross/CrossLinks";
import { formatDate, formatDateTime } from "@/shared/format/format";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHotelService } from "../api/hotelService";
import type { ReservationView } from "../api/hotelService";
import { useGuest, useReservation, useRooms } from "../hooks/useHotel";
import { FolioPanel } from "./FolioPanel";
import { GuestSearchField } from "./GuestSearchField";
import { SCREEN_FRONTDESK, SCREEN_RESERVATIONS } from "./screens";

function CheckInButton({ reservation, onDone }: { reservation: ReservationView; onDone: () => void }) {
  const { t } = useI18n();
  const rooms = useRooms(reservation.roomTypeId);
  const [open, setOpen] = useState(false);
  const [roomId, setRoomId] = useState("");
  return (
    <>
      <button type="button" className="btn primary small" onClick={() => setOpen(true)}>{t("hotel.frontdesk.checkIn")}</button>
      <OperationDialog open={open} title={t("hotel.frontdesk.checkIn")} onClose={() => setOpen(false)}>
        <OperationForm
          submitLabel={t("hotel.frontdesk.checkIn")}
          onCancel={() => setOpen(false)}
          onDone={() => { setOpen(false); onDone(); }}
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
      </OperationDialog>
    </>
  );
}

function AssignGuestButton({ reservation, onDone }: { reservation: ReservationView; onDone: () => void }) {
  const { t } = useI18n();
  const [open, setOpen] = useState(false);
  const [guestId, setGuestId] = useState<string | null>(reservation.guestId);
  return (
    <>
      <button type="button" className="btn small" onClick={() => setOpen(true)}>{t("hotel.reservation.assignGuest")}</button>
      <OperationDialog open={open} title={t("hotel.reservation.assignGuest")} onClose={() => setOpen(false)}>
        <OperationForm
          submitLabel={t("common.save")}
          onCancel={() => setOpen(false)}
          onDone={() => { setOpen(false); onDone(); }}
          build={(reasonCode) => (guestId ? (api) => createHotelService(api).assignGuest(reservation.id, guestId, reasonCode) : null)}
        >
          <GuestSearchField value={guestId} onChange={setGuestId} />
        </OperationForm>
      </OperationDialog>
    </>
  );
}

function GuestName({ guestId }: { guestId: string }) {
  const guest = useGuest(guestId);
  return <>{guest.data ? `${guest.data.firstName} ${guest.data.lastName}` : "…"}</>;
}

function RoomNumber({ roomTypeId, roomId }: { roomTypeId: string; roomId: string }) {
  const rooms = useRooms(roomTypeId);
  return <>{rooms.data?.find((r) => r.id === roomId)?.number ?? "…"}</>;
}

function Fields({ reservation }: { reservation: ReservationView }) {
  const { t, locale } = useI18n();
  const rows: [string, ReactNode][] = [
    [t("common.status"), <StatusBadge key="s" status={reservation.status} />],
    [t("hotel.reservation.arrival"), formatDate(locale, reservation.arrival)],
    [t("hotel.reservation.departure"), formatDate(locale, reservation.departure)],
    [t("hotel.reservation.nightsCol"), reservation.nights],
    [t("hotel.reservation.adults"), reservation.adults],
    [t("hotel.reservation.rate"), <><span className="muted">{reservation.currency}</span> <Amount value={reservation.nightlyRate} /></>],
    [t("hotel.taxRate"), `%${reservation.taxRatePercent}`],
    [t("hotel.reservation.source"), label(t, `hotel.source.${reservation.source}`)],
    [t("hotel.guest"), reservation.guestId ? <GuestName key="g" guestId={reservation.guestId} /> : t("hotel.guest.none")],
    [t("hotel.room"), reservation.roomId ? <RoomNumber key="r" roomTypeId={reservation.roomTypeId} roomId={reservation.roomId} /> : "—"],
    ...(reservation.playerId ? [[t("hotel.reservation.player"), <PlayerLink key="p" playerId={reservation.playerId} />] as [string, ReactNode]] : []),
    [t("hotel.reservation.checkedIn"), reservation.checkedInAt ? formatDateTime(locale, reservation.checkedInAt) : "—"],
    [t("hotel.reservation.checkedOut"), reservation.checkedOutAt ? formatDateTime(locale, reservation.checkedOutAt) : "—"],
  ];
  return (
    <dl className="props">
      {rows.map(([k, v]) => (
        <div key={k}>
          <dt>{k}</dt>
          <dd>{v}</dd>
        </div>
      ))}
    </dl>
  );
}

function DetailContent({ reservationId }: { reservationId: string }) {
  const { t, locale } = useI18n();
  const reservation = useReservation(reservationId);
  const data = reservation.data;
  const reload = () => reservation.reload();
  return (
    <Page
      title={data ? t("hotel.reservation.title", { range: `${formatDate(locale, data.arrival)} → ${formatDate(locale, data.departure)}` }) : t("screen.hotel.reservations")}
      meta={data ? <StatusBadge status={data.status} /> : null}>
      <ProblemAlert error={reservation.error} />
      {data ? (
        <div className="columns">
          <Section title={t("hotel.reservation.details")}>
            <Fields reservation={data} />
            <div className="toolbar-actions">
              <Can screen={SCREEN_RESERVATIONS} action="approve">
                {data.status === "Requested" ? (
                  <>
                    <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createHotelService(api).decide(data.id, true, rc)} onDone={reload} />
                    <ActionButton label={t("common.reject")} call={(rc) => (api) => createHotelService(api).decide(data.id, false, rc)} onDone={reload} />
                  </>
                ) : null}
              </Can>
              <Can screen={SCREEN_RESERVATIONS} action="assign_guest">
                <AssignGuestButton reservation={data} onDone={reload} />
              </Can>
              <Can screen={SCREEN_FRONTDESK} action="check_in">
                {data.status === "Approved" ? <CheckInButton reservation={data} onDone={reload} /> : null}
              </Can>
              <Can screen={SCREEN_FRONTDESK} action="check_out">
                {data.status === "CheckedIn" ? (
                  <ActionButton label={t("hotel.frontdesk.checkOut")} call={(rc) => (api) => createHotelService(api).checkOut(data.id, rc)} onDone={reload} />
                ) : null}
              </Can>
              <Can screen={SCREEN_FRONTDESK} action="no_show">
                {data.status === "Approved" ? (
                  <ActionButton label={t("hotel.frontdesk.noShow")} call={(rc) => (api) => createHotelService(api).noShow(data.id, rc)} onDone={reload} />
                ) : null}
              </Can>
              <Can screen={SCREEN_RESERVATIONS} action="cancel">
                {data.status === "Requested" || data.status === "Approved" ? (
                  <ActionButton label={t("common.cancel")} variant="danger" call={(rc) => (api) => createHotelService(api).cancel(data.id, rc)} onDone={reload} />
                ) : null}
              </Can>
            </div>
          </Section>
          <FolioPanel reservationId={data.id} />
        </div>
      ) : null}
    </Page>
  );
}

export function ReservationDetailPage({ reservationId }: { reservationId: string }) {
  return (
    <ScreenGuard screen={SCREEN_RESERVATIONS}>
      <DetailContent reservationId={reservationId} />
    </ScreenGuard>
  );
}
