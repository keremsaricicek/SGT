"use client";

import Link from "next/link";
import type { ReactNode } from "react";
import { PlayerLink } from "@/shared/cross/CrossLinks";
import { formatDate, formatDateTime } from "@/shared/format/format";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Amount } from "@/shared/ui/layout";
import { StatusBadge } from "@/shared/ui/status";
import type { ReservationView } from "../api/hotelService";
import { useGuest, useRooms } from "../hooks/useHotel";

export function GuestName({ guestId }: { guestId: string }) {
  const guest = useGuest(guestId);
  return <>{guest.data ? `${guest.data.firstName} ${guest.data.lastName}` : "…"}</>;
}

export function RoomNumber({ roomTypeId, roomId }: { roomTypeId: string; roomId: string }) {
  const rooms = useRooms(roomTypeId);
  return <>{rooms.data?.find((r) => r.id === roomId)?.number ?? "…"}</>;
}

/** Rezervasyon özeti (ad, tarih, oda, durum): kimlik değerleri yerine ad, kod ve numara gösterilir. */
export function ReservationFields({ reservation }: { reservation: ReservationView }) {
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

/** Bağlı rezervasyonlar (değiştirme, çoklu oda): tür adı ile bağlantı; kimlik gösterilmez. */
export function LinkedLabel({ kind, href }: { kind: string; href: string }) {
  const { t } = useI18n();
  return (
    <Link className="btn small" href={href}>
      {label(t, `hotel.link.${kind}`)}
    </Link>
  );
}
