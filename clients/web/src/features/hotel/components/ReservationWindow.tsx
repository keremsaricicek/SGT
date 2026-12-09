"use client";

import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { Dialog } from "@/shared/ui/Dialog";
import { formatDate } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Section } from "@/shared/ui/layout";
import { useReservation } from "../hooks/useHotel";
import { FolioPanel } from "./FolioPanel";
import { ReservationActions } from "./ReservationActions";
import { ReservationFields } from "./ReservationFields";

/** Rezervasyon penceresi: oda planında bir bloğa tıklanınca açılır; özet, işlemler ve folyo aynı pencerede. */
export function ReservationWindow({ reservationId, onClose, onChanged }: { reservationId: string; onClose: () => void; onChanged: () => void }) {
  const { t, locale } = useI18n();
  const reservation = useReservation(reservationId);
  const data = reservation.data;
  const title = data ? t("hotel.reservation.title", { range: `${formatDate(locale, data.arrival)} → ${formatDate(locale, data.departure)}` }) : t("hotel.reservation.window");
  return (
    <Dialog open title={title} onClose={onClose}>
      <ProblemAlert error={reservation.error} />
      {data ? (
        <>
          <Section title={t("hotel.reservation.details")}>
            <ReservationFields reservation={data} />
            <ReservationActions
              reservation={data}
              onChanged={() => {
                reservation.reload();
                onChanged();
              }}
            />
          </Section>
          <FolioPanel reservationId={data.id} />
        </>
      ) : null}
    </Dialog>
  );
}
