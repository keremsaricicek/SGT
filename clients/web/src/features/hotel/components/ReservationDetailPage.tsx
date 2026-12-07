"use client";

import { ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { useReservation } from "../hooks/useHotel";
import { FolioPanel } from "./FolioPanel";
import { ReservationActions } from "./ReservationActions";
import { ReservationFields } from "./ReservationFields";
import { SCREEN_RESERVATIONS } from "./screens";

function DetailContent({ reservationId }: { reservationId: string }) {
  const { t, locale } = useI18n();
  const reservation = useReservation(reservationId);
  const data = reservation.data;
  return (
    <Page
      title={data ? t("hotel.reservation.title", { range: `${formatDate(locale, data.arrival)} → ${formatDate(locale, data.departure)}` }) : t("screen.hotel.reservations")}
      meta={data ? <StatusBadge status={data.status} /> : null}>
      <ProblemAlert error={reservation.error} />
      {data ? (
        <div className="columns">
          <Section title={t("hotel.reservation.details")}>
            <ReservationFields reservation={data} />
            <ReservationActions reservation={data} onChanged={() => reservation.reload()} />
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
