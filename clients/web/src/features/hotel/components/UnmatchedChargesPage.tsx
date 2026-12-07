"use client";

import { useMemo, useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createTaxAndCasinoLinkService, UNMATCHED_STATUSES } from "../api/taxAndCasinoLinkService";
import type { ReservationView, UnmatchedChargeView } from "../api/taxAndCasinoLinkService";

const SCREEN = "hotel.folios";

type Dialog = { kind: "assign" | "reject"; charge: UnmatchedChargeView } | null;

function AssignForm({ charge, reservations, roomNumberOf, onCancel, onDone }: {
  charge: UnmatchedChargeView;
  reservations: readonly ReservationView[];
  roomNumberOf: (room: string | null | undefined) => string;
  onCancel: () => void;
  onDone: () => void;
}) {
  const { t } = useI18n();
  const preselected = reservations.find((r) => roomNumberOf(r.roomId) === charge.roomReference)?.id ?? "";
  const [reservationId, setReservationId] = useState(preselected);
  return (
    <OperationForm
      submitLabel={t("hotel.unmatched.assign")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (reservationId ? (api) => createTaxAndCasinoLinkService(api).assignUnmatched(charge.paymentId, reservationId, reasonCode) : null)}
    >
      <p className="info-note span-all">{t("hotel.unmatched.assignHint")}</p>
      <SelectField label={t("hotel.unmatched.pickReservation")} value={reservationId} onChange={(e) => setReservationId(e.target.value)} required>
        <option value="">{t("pick.choose")}</option>
        {reservations.map((r) => (
          <option key={r.id} value={r.id}>
            {roomNumberOf(r.roomId)} · {r.arrival} – {r.departure}
          </option>
        ))}
      </SelectField>
    </OperationForm>
  );
}

function RejectForm({ charge, onCancel, onDone }: { charge: UnmatchedChargeView; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [note, setNote] = useState("");
  return (
    <OperationForm
      submitLabel={t("hotel.unmatched.reject")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (note.trim() ? (api) => createTaxAndCasinoLinkService(api).rejectUnmatched(charge.paymentId, note.trim(), reasonCode) : null)}
    >
      <p className="span-all">
        <span className="muted">{charge.currency}</span> <Amount value={charge.amount} />
      </p>
      <TextField label={t("hotel.unmatched.note")} value={note} onChange={(e) => setNote(e.target.value)} required />
    </OperationForm>
  );
}

/** Eşleşmeyen F&B oda hesabı: konaklayan oda seçilerek folioya atanır ya da gerekçeyle reddedilir. */
function UnmatchedContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const [dialog, setDialog] = useState<Dialog>(null);
  const list = useCursorList<UnmatchedChargeView>(`hotel/unmatched?${status}#${token}`, (api, cursor) =>
    createTaxAndCasinoLinkService(api)
      .unmatched(status, cursor)
      .then((page) => ({ items: page.items, nextCursor: createTaxAndCasinoLinkService(api).nextUnmatchedCursor(page) })),
  );
  const rooms = useApiQuery("hotel/rooms", (api) => createTaxAndCasinoLinkService(api).rooms());
  const inHouse = useApiQuery(`hotel/reservations/in-house#${token}`, (api) => createTaxAndCasinoLinkService(api).inHouseReservations());
  const roomNumbers = useMemo(() => new Map((rooms.data ?? []).map((r) => [r.id, r.number])), [rooms.data]);
  const roomNumberOf = (room: string | null | undefined) => (room ? (roomNumbers.get(room) ?? "—") : "—");
  const reservations = inHouse.data?.items ?? [];
  const reload = () => setToken((n) => n + 1);
  const close = () => setDialog(null);
  return (
    <Page
      title={t("hotel.unmatched.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={<Button icon="refresh" onClick={reload}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={list.error ?? rooms.error ?? inHouse.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {UNMATCHED_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<UnmatchedChargeView>
          label={t("hotel.unmatched.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(c) => c.paymentId}
          columns={[
            { key: "room", header: t("hotel.unmatched.room"), cell: (c) => c.roomReference },
            { key: "amount", header: t("common.amount"), align: "end", cell: (c) => <><span className="muted">{c.currency}</span> <Amount value={c.amount} /></> },
            { key: "reason", header: t("hotel.unmatched.reason"), cell: (c) => c.reason || "—" },
            { key: "status", header: t("common.status"), cell: (c) => <StatusBadge status={c.status} /> },
            { key: "received", header: t("hotel.unmatched.receivedAt"), cell: (c) => formatDateTime(locale, c.receivedAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (c) =>
                c.status === "Pending" ? (
                  <span className="row-actions">
                    {policy.can(SCREEN, "assign_unmatched") ? <Button size="small" variant="primary" onClick={() => setDialog({ kind: "assign", charge: c })}>{t("hotel.unmatched.assign")}</Button> : null}
                    {policy.can(SCREEN, "reject_unmatched") ? <Button size="small" onClick={() => setDialog({ kind: "reject", charge: c })}>{t("hotel.unmatched.reject")}</Button> : null}
                  </span>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={dialog?.kind === "assign"} title={t("hotel.unmatched.assign")} onClose={close}>
        {dialog?.kind === "assign" ? (
          <AssignForm charge={dialog.charge} reservations={reservations} roomNumberOf={roomNumberOf} onCancel={close} onDone={() => { close(); reload(); }} />
        ) : null}
      </OperationDialog>
      <OperationDialog open={dialog?.kind === "reject"} title={t("hotel.unmatched.reject")} onClose={close}>
        {dialog?.kind === "reject" ? <RejectForm charge={dialog.charge} onCancel={close} onDone={() => { close(); reload(); }} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function UnmatchedChargesPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <UnmatchedContent />
    </ScreenGuard>
  );
}
