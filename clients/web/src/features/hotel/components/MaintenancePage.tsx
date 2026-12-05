"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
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
import { createHotelService } from "../api/hotelService";
import type { MaintenanceView } from "../api/hotelService";
import { useMaintenance, useRooms } from "../hooks/useHotel";
import { SCREEN_MAINTENANCE } from "./screens";

export const MAINTENANCE_PRIORITIES = ["Low", "Normal", "High", "Urgent"] as const;
export const MAINTENANCE_STATUSES = ["Open", "InProgress", "Resolved"] as const;

function MaintenanceForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const rooms = useRooms();
  const [roomId, setRoomId] = useState("");
  const [areaLabel, setAreaLabel] = useState("");
  const [description, setDescription] = useState("");
  const [priority, setPriority] = useState<string>("Normal");
  const [outOfOrder, setOutOfOrder] = useState(false);
  const requestId = useRequestId(JSON.stringify([roomId, areaLabel, description, priority, outOfOrder]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        (roomId || areaLabel.trim()) && description.trim()
          ? (api) =>
              createHotelService(api).createMaintenance({
                requestId,
                roomId: roomId || null,
                areaLabel: roomId ? null : areaLabel.trim(),
                description: description.trim(),
                priority,
                outOfOrder,
                reasonCode,
              })
          : null
      }
    >
      <SelectField label={t("hotel.room")} value={roomId} onChange={(e) => setRoomId(e.target.value)}>
        <option value="">{t("common.none")}</option>
        {(rooms.data ?? []).map((r) => (
          <option key={r.id} value={r.id}>{r.number}</option>
        ))}
      </SelectField>
      <TextField label={t("hotel.maintenance.area")} value={areaLabel} onChange={(e) => setAreaLabel(e.target.value)} placeholder={t("hotel.maintenance.areaHint")} />
      <TextField label={t("common.note")} value={description} onChange={(e) => setDescription(e.target.value)} required />
      <SelectField label={t("hotel.maintenance.priority")} value={priority} onChange={(e) => setPriority(e.target.value)} required>
        {MAINTENANCE_PRIORITIES.map((p) => (
          <option key={p} value={p}>{label(t, `hotel.maintenance.priority.${p}`)}</option>
        ))}
      </SelectField>
      <label className="field">
        <span>{t("hotel.maintenance.outOfOrder")}</span>
        <input type="checkbox" checked={outOfOrder} onChange={(e) => setOutOfOrder(e.target.checked)} />
      </label>
    </OperationForm>
  );
}

function MaintenanceContent() {
  const { t, locale } = useI18n();
  const [status, setStatus] = useState("");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useMaintenance(status, token);
  const reload = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("screen.hotel.maintenance")}
      actions={
        <Can screen={SCREEN_MAINTENANCE} action="create">
          <Button size="small" icon="add" onClick={() => setOpen(true)}>{t("hotel.maintenance.new")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {MAINTENANCE_STATUSES.map((s) => (
              <option key={s} value={s}>{label(t, `status.${s}`)}</option>
            ))}
          </SelectField>
        </div>
        <DataGrid<MaintenanceView>
          label={t("screen.hotel.maintenance")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "created", header: t("common.time"), cell: (x) => formatDateTime(locale, x.createdAt) },
            { key: "where", header: t("hotel.maintenance.where"), cell: (x) => x.roomId ?? x.areaLabel ?? "—" },
            { key: "desc", header: t("common.note"), className: "wrap", cell: (x) => x.description },
            { key: "prio", header: t("hotel.maintenance.priority"), cell: (x) => label(t, `hotel.maintenance.priority.${x.priority}`) },
            { key: "oo", header: t("hotel.maintenance.outOfOrder"), cell: (x) => (x.outOfOrder ? t("common.yes") : t("common.no")) },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => (
                <Can screen={SCREEN_MAINTENANCE} action="update">
                  <span className="row-actions">
                    {x.status === "Open" ? (
                      <ActionButton label={t("hotel.maintenance.start")} call={(rc) => (api) => createHotelService(api).startMaintenance(x.id, rc)} onDone={reload} />
                    ) : null}
                    {x.status !== "Resolved" ? (
                      <ActionButton label={t("hotel.maintenance.resolve")} call={(rc) => (api) => createHotelService(api).resolveMaintenance(x.id, rc)} onDone={reload} />
                    ) : null}
                  </span>
                </Can>
              ),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("hotel.maintenance.new")} onClose={() => setOpen(false)}>
        <MaintenanceForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function MaintenancePage() {
  return (
    <ScreenGuard screen={SCREEN_MAINTENANCE}>
      <MaintenanceContent />
    </ScreenGuard>
  );
}
