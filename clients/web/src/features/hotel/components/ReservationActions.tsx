"use client";

import Link from "next/link";
import { useState } from "react";
import { Can, useAccess } from "@/shared/access/AccessProvider";
import { createHotelService } from "../api/hotelService";
import type { ReservationView } from "../api/hotelService";
import { createHotelFrontOfficeService } from "../api/hotelFrontOfficeService";
import type { RoomKeyView } from "../api/hotelFrontOfficeService";
import { useRooms } from "../hooks/useHotel";
import { useReservationExtras, useReservationKeys } from "../hooks/useFrontOffice";
import { formatDateTime } from "@/shared/format/format";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { routes } from "@/shared/navigation/routes";
import { DataGrid } from "@/shared/ui/DataGrid";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Amount, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { DialogButton } from "./DialogButton";
import { SCREEN_FRONTDESK, SCREEN_KEYS, SCREEN_RESERVATIONS } from "./screens";
import { AssignGuestForm, CheckInForm, DepartureFeeForm, GuaranteeForm, IssueKeyForm, ModifyForm, MoveRoomForm } from "./ReservationOps";

interface ActionsProps {
  readonly reservation: ReservationView;
  /** Bir işlem veriyi değiştirdiğinde çağrılır (üst bileşen rezervasyonu yeniden okur). */
  readonly onChanged: () => void;
}

/** Rezervasyon işlemleri: her biri ayrı pencere ya da onay; düğmeler izin kodu ve duruma göre gösterilir. */
export function ReservationActions({ reservation: r, onChanged }: ActionsProps) {
  const { t } = useI18n();
  const { policy } = useAccess();
  const [token, setToken] = useState(0);
  const changed = () => {
    setToken((n) => n + 1);
    onChanged();
  };
  const canKeys = policy.can(SCREEN_KEYS, "issue") || policy.can(SCREEN_KEYS, "cancel");
  const openStay = r.status === "Requested" || r.status === "Approved";
  return (
    <>
      <div className="toolbar-actions">
        <Can screen={SCREEN_RESERVATIONS} action="approve">
          {r.status === "Requested" ? (
            <>
              <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createHotelService(api).decide(r.id, true, rc)} onDone={changed} />
              <ActionButton label={t("common.reject")} call={(rc) => (api) => createHotelService(api).decide(r.id, false, rc)} onDone={changed} />
            </>
          ) : null}
        </Can>
        <Can screen={SCREEN_RESERVATIONS} action="assign_guest">
          <DialogButton label={t("hotel.reservation.assignGuest")} onChanged={changed}>{(ctx) => <AssignGuestForm reservation={r} ctx={ctx} />}</DialogButton>
        </Can>
        <Can screen={SCREEN_RESERVATIONS} action="modify">
          {r.status === "Approved" && r.source === "FrontDesk" ? (
            <DialogButton label={t("hotel.reservation.modify")} onChanged={changed}>{(ctx) => <ModifyForm reservation={r} ctx={ctx} />}</DialogButton>
          ) : null}
        </Can>
        <Can screen={SCREEN_RESERVATIONS} action="guarantee">
          {openStay ? (
            <DialogButton label={t("hotel.reservation.guarantee")} onChanged={changed}>{(ctx) => <GuaranteeForm reservation={r} ctx={ctx} />}</DialogButton>
          ) : null}
        </Can>
        <Can screen={SCREEN_FRONTDESK} action="check_in">
          {r.status === "Approved" ? (
            <DialogButton label={t("hotel.frontdesk.checkIn")} variant="primary" onChanged={changed}>{(ctx) => <CheckInForm reservation={r} ctx={ctx} />}</DialogButton>
          ) : null}
        </Can>
        <Can screen={SCREEN_FRONTDESK} action="move_room">
          {r.status === "CheckedIn" ? (
            <DialogButton label={t("hotel.reservation.moveRoom")} onChanged={changed}>{(ctx) => <MoveRoomForm reservation={r} ctx={ctx} />}</DialogButton>
          ) : null}
        </Can>
        <Can screen={SCREEN_FRONTDESK} action="departure_fee">
          {r.status === "CheckedIn" ? (
            <DialogButton label={t("hotel.reservation.departureFee")} onChanged={changed}>{(ctx) => <DepartureFeeForm reservation={r} ctx={ctx} />}</DialogButton>
          ) : null}
        </Can>
        <Can screen={SCREEN_FRONTDESK} action="check_out">
          {r.status === "CheckedIn" ? (
            <ActionButton label={t("hotel.frontdesk.checkOut")} call={(rc) => (api) => createHotelService(api).checkOut(r.id, rc)} onDone={changed} />
          ) : null}
        </Can>
        <Can screen={SCREEN_FRONTDESK} action="no_show">
          {r.status === "Approved" ? (
            <ActionButton label={t("hotel.frontdesk.noShow")} call={(rc) => (api) => createHotelService(api).noShow(r.id, rc)} onDone={changed} />
          ) : null}
        </Can>
        <Can screen={SCREEN_RESERVATIONS} action="cancel">
          {openStay ? (
            <ActionButton label={t("common.cancel")} variant="danger" call={(rc) => (api) => createHotelService(api).cancel(r.id, rc)} onDone={changed} />
          ) : null}
        </Can>
      </div>
      <ReservationExtras reservation={r} token={token} />
      {canKeys && r.status === "CheckedIn" ? <ReservationKeys reservation={r} token={token} onChanged={changed} /> : null}
    </>
  );
}

/** Garanti ve depozito özeti ile bağlı rezervasyonlar. */
function ReservationExtras({ reservation: r, token }: { reservation: ReservationView; token: number }) {
  const { t } = useI18n();
  const extras = useReservationExtras(r.id, token);
  const data = extras.data;
  return (
    <Section title={t("hotel.reservation.guaranteeSummary")}>
      <ProblemAlert error={extras.error} />
      {data ? (
        <dl className="props">
          <div>
            <dt>{t("hotel.guarantee.kind")}</dt>
            <dd>{label(t, `hotel.guarantee.${data.guaranteeKind}`)}</dd>
          </div>
          <div>
            <dt>{t("hotel.guarantee.amount")}</dt>
            <dd><Amount value={data.depositAmount} /></dd>
          </div>
          <div>
            <dt>{t("hotel.guarantee.paid")}</dt>
            <dd><Amount value={data.depositPaid} /></dd>
          </div>
          <div>
            <dt>{t("hotel.reservation.linked")}</dt>
            <dd>
              {data.links.length === 0
                ? t("common.none")
                : data.links.map((link) => (
                    <Link key={`${link.kind}-${link.relatedId}`} className="btn small" href={routes.hotelReservation(link.relatedId)}>
                      {label(t, `hotel.link.${link.kind}`)}
                    </Link>
                  ))}
            </dd>
          </div>
        </dl>
      ) : null}
    </Section>
  );
}

/** Oda anahtarları: basılanlar listelenir, aktif olanlar iptal edilir (ayrı pencere ve gerekçe). */
function ReservationKeys({ reservation: r, token, onChanged }: { reservation: ReservationView; token: number; onChanged: () => void }) {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const keys = useReservationKeys(r.id, token);
  const rooms = useRooms(r.roomTypeId);
  const roomNumber = (id: string) => rooms.data?.find((x) => x.id === id)?.number ?? "…";
  return (
    <Section flush title={t("hotel.reservation.keys")}>
      <ProblemAlert error={keys.error} />
      {policy.can(SCREEN_KEYS, "issue") ? (
        <div className="row-actions">
          <DialogButton label={t("hotel.key.issue")} variant="primary" onChanged={onChanged}>{(ctx) => <IssueKeyForm reservation={r} ctx={ctx} />}</DialogButton>
        </div>
      ) : null}
      <DataGrid<RoomKeyView>
        label={t("hotel.reservation.keys")}
        rows={keys.data}
        loading={keys.loading}
        density="compact"
        rowKey={(x) => x.id}
        columns={[
          { key: "room", header: t("hotel.room"), cell: (x) => roomNumber(x.roomId) },
          { key: "from", header: t("hotel.key.validFrom"), cell: (x) => formatDateTime(locale, x.validFrom) },
          { key: "to", header: t("hotel.key.validTo"), cell: (x) => formatDateTime(locale, x.validTo) },
          { key: "status", header: t("common.status"), cell: (x) => label(t, `hotel.key.status.${x.status}`) },
          {
            key: "actions",
            header: <span className="visually-hidden">{t("common.operations")}</span>,
            className: "actions",
            cell: (x) =>
              x.status === "Active" && policy.can(SCREEN_KEYS, "cancel") ? (
                <ActionButton label={t("hotel.key.cancel")} variant="danger" call={(rc) => (api) => createHotelFrontOfficeService(api).cancelKey(x.id, rc)} onDone={onChanged} />
              ) : null,
          },
        ]}
      />
    </Section>
  );
}

