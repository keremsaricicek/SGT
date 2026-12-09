"use client";

import { useState } from "react";
import { Can, useAccess } from "@/shared/access/AccessProvider";
import { formatDate, todayLocal } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { ReservationItem } from "../api/hotelService";
import { useReservations, useRoomTypes } from "../hooks/useHotel";
import { useDepartures } from "../hooks/useFrontOffice";
import { DialogButton } from "./DialogButton";
import { addDays } from "./tapeChart";
import { ReservationWindow } from "./ReservationWindow";
import { SCREEN_FRONTDESK, SCREEN_REPORT_HOTEL } from "./screens";
import { TapeChart } from "./TapeChart";
import { WalkInForm } from "./WalkInForm";

const DAY_OPTIONS = [7, 14, 30] as const;
/** Oda planı penceresinden önce gelmiş ama hâlâ konaklayan misafirler için geriye dönük arama payı (gün). */
const LOOKBACK_DAYS = 30;

/** Oda planı sekmesi: tarih ve gün aralığı, walk-in, oda × gün şeridi, varış ve ayrılış listeleri. */
export function PlanningPanel() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const types = useRoomTypes();
  const [start, setStart] = useState(todayLocal());
  const [days, setDays] = useState<number>(14);
  const [token, setToken] = useState(0);
  const [selected, setSelected] = useState<string | null>(null);
  const windowList = useReservations({ arrivalFrom: addDays(start, -LOOKBACK_DAYS), arrivalTo: addDays(start, days - 1) }, token);
  const arrivals = useReservations({ arrivalFrom: start, arrivalTo: start }, token);
  const departures = useDepartures(start, token);
  const typeCode = (id: string) => types.data?.find((x) => x.id === id)?.code ?? "—";
  const reload = () => setToken((n) => n + 1);

  return (
    <>
      <ProblemAlert error={windowList.error ?? arrivals.error ?? types.error} />
      <Section flush>
        <div className="grid-filter">
          <TextField label={t("hotel.plan.start")} type="date" value={start} onChange={(e) => e.target.value && setStart(e.target.value)} />
          <SelectField label={t("hotel.plan.days")} value={String(days)} onChange={(e) => setDays(Number(e.target.value))}>
            {DAY_OPTIONS.map((d) => (
              <option key={d} value={d}>{t("hotel.plan.dayCount", { count: d })}</option>
            ))}
          </SelectField>
          <Button size="small" icon="refresh" onClick={reload}>{t("common.refresh")}</Button>
          <Can screen={SCREEN_FRONTDESK} action="walk_in">
            <DialogButton label={t("hotel.walkIn.new")} icon="add" variant="primary" onChanged={reload}>
              {(ctx) => <WalkInForm ctx={ctx} />}
            </DialogButton>
          </Can>
        </div>
      </Section>
      <Section flush title={t("hotel.plan.title")}>
        <TapeChart start={start} days={days} reservations={windowList.items ?? []} onSelect={setSelected} />
        <LoadMore show={windowList.hasMore} pending={windowList.loadingMore} onClick={() => void windowList.loadMore()} />
      </Section>
      <div className="columns">
        <Section flush title={`${t("hotel.plan.arrivals")} · ${formatDate(locale, start)}`} aside={arrivals.items ? t("common.records", { count: arrivals.items.length }) : null}>
          <DataGrid<ReservationItem>
            label={t("hotel.plan.arrivals")}
            rows={arrivals.items}
            loading={arrivals.loading}
            density="compact"
            rowKey={(x) => x.id}
            columns={[
              { key: "type", header: t("hotel.roomType"), cell: (x) => typeCode(x.roomTypeId) },
              { key: "nights", header: t("hotel.reservation.nightsCol"), align: "end", cell: (x) => x.nights },
              { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
              {
                key: "open",
                header: <span className="visually-hidden">{t("common.operations")}</span>,
                className: "actions",
                cell: (x) => (
                  <Button size="small" onClick={() => setSelected(x.id)}>{t("common.details")}</Button>
                ),
              },
            ]}
          />
          <LoadMore show={arrivals.hasMore} pending={arrivals.loadingMore} onClick={() => void arrivals.loadMore()} />
        </Section>
        {policy.canView(SCREEN_REPORT_HOTEL) ? (
          <Section flush title={`${t("hotel.plan.departures")} · ${formatDate(locale, start)}`} aside={departures.data ? t("common.records", { count: Number(departures.data.totalRows) }) : null}>
            <DataGrid<string[]>
              label={t("hotel.plan.departures")}
              rows={departures.data?.rows}
              loading={departures.loading}
              density="compact"
              rowKey={(row) => row.join("|")}
              columns={(departures.data?.columns ?? []).map((column, index) => ({
                key: column.key,
                header: column.title,
                align: column.numeric ? "end" : undefined,
                cell: (row: string[]) => row[index] ?? "",
              }))}
            />
          </Section>
        ) : null}
      </div>
      {selected ? (
        <ReservationWindow reservationId={selected} onClose={() => setSelected(null)} onChanged={reload} />
      ) : null}
    </>
  );
}

