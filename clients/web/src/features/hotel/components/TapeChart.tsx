"use client";

import { Fragment, useMemo } from "react";
import { formatDate, todayLocal } from "@/shared/format/format";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { ReservationItem } from "../api/hotelService";
import { useRooms, useRoomTypes } from "../hooks/useHotel";
import { addDays, buildTapeRows, dayNumber, isoFromDayNumber } from "./tapeChart";
import type { TapeBlock, TapeRow } from "./tapeChart";
import styles from "./TapeChart.module.css";

const LANE_HEIGHT = 30;
const ROW_MIN_HEIGHT = 36;

interface TapeChartProps {
  readonly start: string;
  readonly days: number;
  readonly reservations: readonly ReservationItem[];
  readonly onSelect: (reservationId: string) => void;
}

/** Oda × gün şeridi: her bloğa tıklamak rezervasyon penceresini açar. Kimlik yerine oda numarası ve tip kodu gösterilir. */
export function TapeChart({ start, days, reservations, onSelect }: TapeChartProps) {
  const { t, locale } = useI18n();
  const rooms = useRooms();
  const types = useRoomTypes();
  const today = todayLocal();
  const typeCode = (id: string) => types.data?.find((x) => x.id === id)?.code ?? "—";
  const rows = useMemo<TapeRow[]>(
    () => buildTapeRows(reservations, rooms.data ?? [], start, days),
    [reservations, rooms.data, start, days],
  );
  const roomById = useMemo(() => new Map((rooms.data ?? []).map((r) => [r.id, r])), [rooms.data]);
  const headers = Array.from({ length: days }, (_, i) => {
    const iso = isoFromDayNumber(dayNumber(start) + i);
    const date = new Date(`${iso}T00:00:00Z`);
    return {
      iso,
      weekday: new Intl.DateTimeFormat(locale, { weekday: "short", timeZone: "UTC" }).format(date),
      day: date.getUTCDate(),
    };
  });
  const endLabel = addDays(start, days - 1);

  const blockLabel = (block: TapeBlock) => `${typeCode(block.roomTypeId)} · ${label(t, `status.${block.status}`)}`;

  return (
    <div>
      <div className={styles.legend} aria-label={t("hotel.plan.legend")}>
        <span>{formatDate(locale, start)} – {formatDate(locale, endLabel)}</span>
        <span>{t("hotel.plan.hint")}</span>
      </div>
      <div className={styles.scroll}>
        <div
          className={styles.grid}
          role="group"
          aria-label={t("hotel.plan.title")}
          style={{ gridTemplateColumns: `minmax(120px, 160px) repeat(${days}, minmax(52px, 1fr))` }}
        >
          <div className={styles.corner}>{t("hotel.plan.room")}</div>
          {headers.map((h) => (
            <div key={h.iso} className={styles.day} data-today={h.iso === today ? "true" : "false"}>
              {h.weekday} {h.day}
            </div>
          ))}
          {rows.length === 0 ? <p className="muted" style={{ gridColumn: "1 / -1", padding: "var(--space-4)" }}>{t("common.noRecords")}</p> : null}
          {rows.map((row) => {
            const room = row.roomId ? roomById.get(row.roomId) : undefined;
            return (
              <Fragment key={row.roomId ?? "unassigned"}>
                <div className={styles.rowHead}>
                  {room ? (
                    <>
                      <strong>{room.number}</strong>
                      <span>{typeCode(room.roomTypeId)}</span>
                    </>
                  ) : (
                    <strong>{t("hotel.plan.unassigned")}</strong>
                  )}
                </div>
                <div
                  className={styles.rowBody}
                  style={{ gridColumn: `2 / span ${days}`, height: Math.max(ROW_MIN_HEIGHT, row.lanes * LANE_HEIGHT + 6) }}
                >
                  {Array.from({ length: days }, (_, i) => (
                    <span key={i} className={styles.dayLine} style={{ left: `${(i / days) * 100}%` }} aria-hidden="true" />
                  ))}
                  {row.blocks.map((block) => (
                    <button
                      key={block.reservationId}
                      type="button"
                      className={styles.block}
                      data-status={block.status}
                      style={{ left: `${(block.start / days) * 100}%`, width: `${((block.end - block.start) / days) * 100}%`, top: block.lane * LANE_HEIGHT + 3 }}
                      title={`${formatDate(locale, block.arrival)} – ${formatDate(locale, block.departure)} · ${blockLabel(block)}`}
                      aria-label={`${formatDate(locale, block.arrival)} – ${formatDate(locale, block.departure)} · ${blockLabel(block)}`}
                      onClick={() => onSelect(block.reservationId)}
                    >
                      {blockLabel(block)}
                    </button>
                  ))}
                </div>
              </Fragment>
            );
          })}
        </div>
      </div>
    </div>
  );
}
