"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createAssistantService } from "../api/assistantService";
import type { StayRequestView } from "../api/assistantService";
import { SCREEN_STAY_REQUESTS } from "./screens";

export const STAY_STATUSES = ["Pending", "Approved", "Rejected"] as const;

function CreateStayForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [playerId, setPlayerId] = useState("");
  const [checkIn, setCheckIn] = useState("");
  const [checkOut, setCheckOut] = useState("");
  const [guests, setGuests] = useState("1");
  const [note, setNote] = useState("");
  const requestId = useRequestId(JSON.stringify([playerId, checkIn, checkOut, guests, note]));
  return (
    <OperationForm
      submitLabel={t("assistant.stay.create")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const count = Number(guests);
        return playerId.trim() && checkIn && checkOut && checkOut > checkIn && Number.isInteger(count) && count > 0
          ? (api) =>
              createAssistantService(api).createStayRequest({
                requestId,
                playerId: playerId.trim(),
                checkIn,
                checkOut,
                guests: String(count),
                note: note.trim() || null,
                reasonCode: reasonCode || null,
              })
          : null;
      }}
    >
      <TextField label={t("assistant.stay.player")} value={playerId} onChange={(e) => setPlayerId(e.target.value)} required autoComplete="off" />
      <TextField label={t("common.from")} type="date" value={checkIn} onChange={(e) => setCheckIn(e.target.value)} required />
      <TextField label={t("common.to")} type="date" value={checkOut} onChange={(e) => setCheckOut(e.target.value)} required />
      <TextField label={t("assistant.stay.guests")} type="number" min={1} step={1} value={guests} onChange={(e) => setGuests(e.target.value)} required />
      <TextField label={t("assistant.stay.note")} maxLength={200} value={note} onChange={(e) => setNote(e.target.value)} autoComplete="off" />
    </OperationForm>
  );
}

/** Durak talebi: misafirin oda ihtiyacı. Asistan üzerinden gelen talepler "Asistan aracılığıyla" ile işaretlenir. */
export function StayRequestsContent() {
  const { t, locale } = useI18n();
  const [status, setStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useCursorList<StayRequestView>(`assistant/stay-requests?${status}#${token}`, (api, cursor) =>
    createAssistantService(api).stayRequests(status, cursor),
  );
  const reload = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("screen.assistant.stay_requests")}
      actions={
        <Can screen={SCREEN_STAY_REQUESTS} action="create">
          <Button size="small" icon="add" onClick={() => setOpen(true)}>{t("assistant.stay.create")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {STAY_STATUSES.map((s) => (
              <option key={s} value={s}>{t(`status.${s}`)}</option>
            ))}
          </SelectField>
        </div>
        <DataGrid<StayRequestView>
          label={t("screen.assistant.stay_requests")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "player", header: t("assistant.stay.player"), cell: (x) => x.playerId.slice(0, 8) },
            { key: "in", header: t("common.from"), cell: (x) => formatDate(locale, x.checkIn) },
            { key: "out", header: t("common.to"), cell: (x) => formatDate(locale, x.checkOut) },
            { key: "guests", header: t("assistant.stay.guests"), align: "end", cell: (x) => String(x.guests) },
            {
              key: "source",
              header: t("assistant.stay.source"),
              cell: (x) => (x.viaAssistant ? t("assistant.viaAssistant") : t("assistant.stay.direct")),
            },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) =>
                x.status === "Pending" ? (
                  <Can screen={SCREEN_STAY_REQUESTS} action="approve">
                    <span className="row-actions">
                      <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createAssistantService(api).decideStayRequest(x.id, true, rc)} onDone={reload} />
                      <ActionButton label={t("common.reject")} call={(rc) => (api) => createAssistantService(api).decideStayRequest(x.id, false, rc)} onDone={reload} />
                    </span>
                  </Can>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("assistant.stay.create")} onClose={() => setOpen(false)}>
        <CreateStayForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function StayRequestsPage() {
  return (
    <ScreenGuard screen={SCREEN_STAY_REQUESTS}>
      <StayRequestsContent />
    </ScreenGuard>
  );
}
