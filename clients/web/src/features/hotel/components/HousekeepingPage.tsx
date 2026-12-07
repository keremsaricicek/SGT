"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { UserLookupField } from "@/shared/lookup/UserLookupField";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { createHotelFrontOfficeService, HOUSEKEEPING_KINDS, HOUSEKEEPING_STATUSES } from "../api/hotelFrontOfficeService";
import type { HousekeepingTaskView, RoomStatusRow } from "../api/hotelFrontOfficeService";
import { createHotelService } from "../api/hotelService";
import { useRoomTypes, useRooms } from "../hooks/useHotel";
import { useHousekeepingTasks, useRoomStatus, useUserNames } from "../hooks/useFrontOffice";
import { DialogButton } from "./DialogButton";
import type { DialogContext } from "./DialogButton";
import { SCREEN_HOUSEKEEPING } from "./screens";

const COUNT_KEYS = ["total", "occupied", "vacant", "dirty", "cleaning", "clean", "inspected", "outOfOrder"] as const;

/** Oda durum panosu: her odanın kat hizmeti durumu, doluluk, çıkış ve açık görev sayısı; temizlik geçişleri bu panodan yapılır. */
function RoomBoard({ token, onChanged }: { token: number; onChanged: () => void }) {
  const { t } = useI18n();
  const types = useRoomTypes();
  const [typeId, setTypeId] = useState("");
  const board = useRoomStatus(typeId, token);
  const typeCode = (id: string) => types.data?.find((x) => x.id === id)?.code ?? "—";
  const report = board.data;
  return (
    <Section flush title={t("hotel.housekeeping.board")}>
      <div className="grid-filter">
        <SelectField label={t("hotel.roomType")} value={typeId} onChange={(e) => setTypeId(e.target.value)}>
          <option value="">{t("common.all")}</option>
          {(types.data ?? []).map((rt) => (
            <option key={rt.id} value={rt.id}>{rt.code}</option>
          ))}
        </SelectField>
      </div>
      <ProblemAlert error={board.error} />
      {report ? (
        <p className="row-actions muted">
          {COUNT_KEYS.map((k) => (
            <span key={k}>{t(`hotel.housekeeping.count.${k}`)}: {report[k]}</span>
          ))}
        </p>
      ) : null}
      <DataGrid<RoomStatusRow>
        label={t("hotel.housekeeping.board")}
        rows={report?.rooms}
        loading={board.loading}
        rowKey={(x) => x.roomId}
        columns={[
          { key: "no", header: t("hotel.room.number"), cell: (x) => x.number },
          { key: "floor", header: t("hotel.room.floor"), align: "end", cell: (x) => x.floor },
          { key: "type", header: t("hotel.roomType"), cell: (x) => typeCode(x.roomTypeId) },
          { key: "hk", header: t("hotel.housekeeping.state"), cell: (x) => <StatusBadge status={x.housekeeping} /> },
          { key: "occ", header: t("hotel.housekeeping.occupancy"), cell: (x) => label(t, `hotel.housekeeping.occupancy.${x.occupancy}`) },
          { key: "due", header: t("hotel.housekeeping.dueOut"), cell: (x) => (x.dueOut ? t("common.yes") : t("common.no")) },
          { key: "tasks", header: t("hotel.housekeeping.openTasks"), align: "end", cell: (x) => x.openTasks },
          {
            key: "actions",
            header: <span className="visually-hidden">{t("common.operations")}</span>,
            className: "actions",
            cell: (x) => (
              <span className="row-actions">
                <Can screen={SCREEN_HOUSEKEEPING} action="update">
                  {x.housekeeping === "Dirty" ? (
                    <ActionButton label={t("hotel.housekeeping.start")} call={(rc) => (api) => createHotelService(api).housekeeping(x.roomId, "start", rc)} onDone={onChanged} />
                  ) : null}
                  {x.housekeeping === "Cleaning" ? (
                    <ActionButton label={t("hotel.housekeeping.finish")} call={(rc) => (api) => createHotelService(api).housekeeping(x.roomId, "finish", rc)} onDone={onChanged} />
                  ) : null}
                </Can>
                <Can screen={SCREEN_HOUSEKEEPING} action="inspect">
                  {x.housekeeping === "Clean" ? (
                    <ActionButton label={t("hotel.housekeeping.inspect")} call={(rc) => (api) => createHotelService(api).housekeeping(x.roomId, "inspect", rc)} onDone={onChanged} />
                  ) : null}
                </Can>
              </span>
            ),
          },
        ]}
      />
    </Section>
  );
}

function AssignTaskForm({ ctx }: { ctx: DialogContext }) {
  const { t } = useI18n();
  const rooms = useRooms();
  const [roomId, setRoomId] = useState("");
  const [kind, setKind] = useState<string>("Cleaning");
  const [assignedTo, setAssignedTo] = useState("");
  const [note, setNote] = useState("");
  const taskId = useRequestId(JSON.stringify([roomId, kind, assignedTo, note]));
  return (
    <OperationForm
      submitLabel={t("hotel.housekeeping.assign")}
      onCancel={ctx.close}
      onDone={() => {
        ctx.close();
        ctx.changed();
      }}
      build={(reasonCode) =>
        roomId && assignedTo
          ? (api) => createHotelFrontOfficeService(api).assignTask({ taskId, roomId, assignedTo, kind, note: note.trim() || null, reasonCode })
          : null
      }
    >
      <SelectField label={t("hotel.room")} value={roomId} onChange={(e) => setRoomId(e.target.value)} required>
        <option value="">{t("common.select")}</option>
        {(rooms.data ?? []).filter((r) => r.active).map((r) => (
          <option key={r.id} value={r.id}>{r.number}</option>
        ))}
      </SelectField>
      <SelectField label={t("hotel.housekeeping.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {HOUSEKEEPING_KINDS.map((k) => (
          <option key={k} value={k}>{label(t, `hotel.housekeeping.kind.${k}`)}</option>
        ))}
      </SelectField>
      <UserLookupField value={assignedTo} onChange={setAssignedTo} label={t("hotel.housekeeping.staff")} required />
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} />
    </OperationForm>
  );
}

/** Kat görevleri: listele, ata, başlat / bitir / iptal. */
function TaskList({ token, onChanged }: { token: number; onChanged: () => void }) {
  const { t, locale } = useI18n();
  const [status, setStatus] = useState("");
  const tasks = useHousekeepingTasks({ status: status || undefined }, token);
  const rooms = useRooms();
  const names = useUserNames();
  const roomNumber = (id: string) => rooms.data?.find((r) => r.id === id)?.number ?? "—";
  const staffName = (id: string) => names.data?.get(id) ?? "—";
  return (
    <Section flush title={t("hotel.housekeeping.tasks")}>
      <div className="grid-filter">
        <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
          <option value="">{t("common.all")}</option>
          {HOUSEKEEPING_STATUSES.map((s) => (
            <option key={s} value={s}>{label(t, `status.${s}`)}</option>
          ))}
        </SelectField>
      </div>
      <ProblemAlert error={tasks.error} />
      <DataGrid<HousekeepingTaskView>
        label={t("hotel.housekeeping.tasks")}
        rows={tasks.items}
        loading={tasks.loading}
        density="compact"
        rowKey={(x) => x.id}
        columns={[
          { key: "room", header: t("hotel.room"), cell: (x) => roomNumber(x.roomId) },
          { key: "kind", header: t("hotel.housekeeping.kind"), cell: (x) => label(t, `hotel.housekeeping.kind.${x.kind}`) },
          { key: "staff", header: t("hotel.housekeeping.staff"), cell: (x) => staffName(x.assignedTo) },
          { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
          { key: "created", header: t("common.createdAt"), cell: (x) => formatDateTime(locale, x.createdAt) },
          { key: "note", header: t("common.note"), cell: (x) => x.note ?? "" },
          {
            key: "actions",
            header: <span className="visually-hidden">{t("common.operations")}</span>,
            className: "actions",
            cell: (x) => (
              <Can screen={SCREEN_HOUSEKEEPING} action="update">
                <span className="row-actions">
                  {x.status === "Assigned" ? (
                    <ActionButton label={t("hotel.housekeeping.taskStart")} call={(rc) => (api) => createHotelFrontOfficeService(api).taskAction(x.id, "start", rc)} onDone={onChanged} />
                  ) : null}
                  {x.status === "InProgress" ? (
                    <ActionButton label={t("hotel.housekeeping.taskComplete")} call={(rc) => (api) => createHotelFrontOfficeService(api).taskAction(x.id, "complete", rc)} onDone={onChanged} />
                  ) : null}
                  {x.status === "Assigned" || x.status === "InProgress" ? (
                    <ActionButton label={t("common.cancel")} variant="danger" call={(rc) => (api) => createHotelFrontOfficeService(api).taskAction(x.id, "cancel", rc)} onDone={onChanged} />
                  ) : null}
                </span>
              </Can>
            ),
          },
        ]}
      />
      <LoadMore show={tasks.hasMore} pending={tasks.loadingMore} onClick={() => void tasks.loadMore()} />
    </Section>
  );
}

function HousekeepingContent() {
  const { t } = useI18n();
  const { policy } = useAccess();
  const [token, setToken] = useState(0);
  const reload = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("screen.hotel.housekeeping")}
      actions={
        policy.can(SCREEN_HOUSEKEEPING, "assign") ? (
          <DialogButton label={t("hotel.housekeeping.assign")} icon="add" variant="primary" onChanged={reload}>
            {(ctx) => <AssignTaskForm ctx={ctx} />}
          </DialogButton>
        ) : null
      }>
      <RoomBoard token={token} onChanged={reload} />
      <TaskList token={token} onChanged={reload} />
    </Page>
  );
}

export function HousekeepingPage() {
  return (
    <ScreenGuard screen={SCREEN_HOUSEKEEPING}>
      <HousekeepingContent />
    </ScreenGuard>
  );
}

