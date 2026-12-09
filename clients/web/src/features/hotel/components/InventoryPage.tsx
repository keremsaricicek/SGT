"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { CURRENCIES } from "@/shared/format/decimal";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHotelService } from "../api/hotelService";
import type { RoomTypeView, RoomView } from "../api/hotelService";
import { useRoomTypes, useRooms } from "../hooks/useHotel";
import { SCREEN_ROOMS, SCREEN_ROOM_TYPES } from "./screens";

function RoomTypeForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [maxOccupancy, setMaxOccupancy] = useState("2");
  const [currency, setCurrency] = useState("TRY");
  const [nightlyRate, setNightlyRate] = useState("");
  const [taxRate, setTaxRate] = useState("");
  const roomTypeId = useRequestId(JSON.stringify([code, name, maxOccupancy, currency, nightlyRate, taxRate]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        code.trim() && name.trim() && nightlyRate.trim() && taxRate.trim()
          ? (api) =>
              createHotelService(api).defineRoomType({
                roomTypeId,
                code: code.trim(),
                name: name.trim(),
                maxOccupancy: Number(maxOccupancy),
                currency,
                nightlyRate: nightlyRate.trim(),
                taxRatePercent: taxRate.trim(),
                reasonCode,
              })
          : null
      }
    >
      <TextField label={t("hotel.roomType.code")} value={code} onChange={(e) => setCode(e.target.value)} required />
      <TextField label={t("common.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <TextField label={t("hotel.roomType.maxOccupancy")} inputMode="numeric" value={maxOccupancy} onChange={(e) => setMaxOccupancy(e.target.value)} required />
      <SelectField label={t("common.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)} required>
        {CURRENCIES.map((c) => (
          <option key={c}>{c}</option>
        ))}
      </SelectField>
      <TextField label={t("hotel.roomType.nightlyRate")} inputMode="decimal" value={nightlyRate} onChange={(e) => setNightlyRate(e.target.value)} required />
      <TextField label={t("hotel.taxRate")} inputMode="decimal" value={taxRate} onChange={(e) => setTaxRate(e.target.value)} required />
    </OperationForm>
  );
}

function RoomForm({ roomTypes, onCancel, onDone }: { roomTypes: readonly RoomTypeView[]; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [number, setNumber] = useState("");
  const [floor, setFloor] = useState("1");
  const [roomTypeId, setRoomTypeId] = useState(roomTypes[0]?.id ?? "");
  const id = useRequestId(JSON.stringify([number, floor, roomTypeId]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        number.trim() && roomTypeId
          ? (api) => createHotelService(api).defineRoom({ roomId: id, number: number.trim(), floor: Number(floor), roomTypeId, reasonCode })
          : null
      }
    >
      <TextField label={t("hotel.room.number")} value={number} onChange={(e) => setNumber(e.target.value)} required />
      <TextField label={t("hotel.room.floor")} inputMode="numeric" value={floor} onChange={(e) => setFloor(e.target.value)} required />
      <SelectField label={t("hotel.roomType")} value={roomTypeId} onChange={(e) => setRoomTypeId(e.target.value)} required>
        {roomTypes.map((rt) => (
          <option key={rt.id} value={rt.id}>
            {rt.code} · {rt.name}
          </option>
        ))}
      </SelectField>
    </OperationForm>
  );
}

function RoomTypeEditForm({ roomType, onCancel, onDone }: { roomType: RoomTypeView; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [name, setName] = useState(roomType.name);
  const [maxOccupancy, setMaxOccupancy] = useState(String(roomType.maxOccupancy));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        name.trim() && Number(maxOccupancy) > 0
          ? (api) => createHotelService(api).updateRoomType(roomType.id, { name: name.trim(), maxOccupancy: Number(maxOccupancy), reasonCode })
          : null
      }
    >
      <TextField label={t("common.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <TextField label={t("hotel.roomType.maxOccupancy")} inputMode="numeric" value={maxOccupancy} onChange={(e) => setMaxOccupancy(e.target.value)} required />
    </OperationForm>
  );
}

function RoomTypeRowActions({ roomType, onChanged }: { roomType: RoomTypeView; onChanged: () => void }) {
  const { t } = useI18n();
  const [open, setOpen] = useState(false);
  return (
    <span className="row-actions">
      <Can screen={SCREEN_ROOM_TYPES} action="edit">
        <Button size="small" onClick={() => setOpen(true)}>{t("common.edit")}</Button>
      </Can>
      <Can screen={SCREEN_ROOM_TYPES} action="deactivate">
        <ActionButton
          label={roomType.active ? t("hotel.deactivate") : t("hotel.activate")}
          title={roomType.name}
          call={(rc) => (api) => createHotelService(api).setRoomTypeActive(roomType.id, !roomType.active, rc)}
          onDone={onChanged}
        />
      </Can>
      <OperationDialog open={open} title={t("hotel.roomType.edit")} onClose={() => setOpen(false)}>
        <RoomTypeEditForm roomType={roomType} onCancel={() => setOpen(false)} onDone={() => { setOpen(false); onChanged(); }} />
      </OperationDialog>
    </span>
  );
}

function RoomEditForm({ room, onCancel, onDone }: { room: RoomView; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [number, setNumber] = useState(room.number);
  const [floor, setFloor] = useState(String(room.floor));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        number.trim() ? (api) => createHotelService(api).updateRoom(room.id, { number: number.trim(), floor: Number(floor), reasonCode }) : null
      }
    >
      <TextField label={t("hotel.room.number")} value={number} onChange={(e) => setNumber(e.target.value)} required />
      <TextField label={t("hotel.room.floor")} inputMode="numeric" value={floor} onChange={(e) => setFloor(e.target.value)} required />
    </OperationForm>
  );
}

function RoomRowActions({ room, onChanged }: { room: RoomView; onChanged: () => void }) {
  const { t } = useI18n();
  const [open, setOpen] = useState(false);
  return (
    <span className="row-actions">
      <Can screen={SCREEN_ROOMS} action="edit">
        <Button size="small" onClick={() => setOpen(true)}>{t("common.edit")}</Button>
      </Can>
      <Can screen={SCREEN_ROOMS} action="deactivate">
        <ActionButton
          label={room.active ? t("hotel.deactivate") : t("hotel.activate")}
          title={room.number}
          call={(rc) => (api) => createHotelService(api).setRoomActive(room.id, !room.active, rc)}
          onDone={onChanged}
        />
      </Can>
      <OperationDialog open={open} title={t("hotel.room.edit")} onClose={() => setOpen(false)}>
        <RoomEditForm room={room} onCancel={() => setOpen(false)} onDone={() => { setOpen(false); onChanged(); }} />
      </OperationDialog>
    </span>
  );
}

function RoomTypesSection() {
  const { t } = useI18n();
  const types = useRoomTypes();
  const [open, setOpen] = useState(false);
  return (
    <Section
      title={t("hotel.roomTypes")}
      aside={
        <Can screen={SCREEN_ROOM_TYPES} action="define">
          <Button size="small" icon="add" onClick={() => setOpen(true)}>{t("common.add")}</Button>
        </Can>
      }
      flush
    >
      <ProblemAlert error={types.error} />
      <DataGrid<RoomTypeView>
        label={t("hotel.roomTypes")}
        rows={types.data}
        loading={types.loading}
        rowKey={(x) => x.id}
        columns={[
          { key: "code", header: t("hotel.roomType.code"), cell: (x) => x.code },
          { key: "name", header: t("common.name"), cell: (x) => x.name },
          { key: "occ", header: t("hotel.roomType.maxOccupancy"), align: "end", cell: (x) => x.maxOccupancy },
          { key: "rate", header: t("hotel.roomType.nightlyRate"), align: "end", cell: (x) => <><span className="muted">{x.currency}</span> <Amount value={x.nightlyRate} /></> },
          { key: "tax", header: t("hotel.taxRate"), align: "end", cell: (x) => `%${x.taxRatePercent}` },
          { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.active ? "Active" : "Inactive"} /> },
          {
            key: "actions",
            header: <span className="visually-hidden">{t("common.operations")}</span>,
            className: "actions",
            cell: (x) => <RoomTypeRowActions roomType={x} onChanged={() => types.reload()} />,
          },
        ]}
      />
      <OperationDialog open={open} title={t("hotel.roomType.define")} onClose={() => setOpen(false)}>
        <RoomTypeForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); types.reload(); }} />
      </OperationDialog>
    </Section>
  );
}

function RoomsSection() {
  const { t } = useI18n();
  const types = useRoomTypes();
  const [filter, setFilter] = useState("");
  const [open, setOpen] = useState(false);
  const rooms = useRooms(filter || undefined);
  const typeName = (id: string) => types.data?.find((x) => x.id === id)?.code ?? "—";
  return (
    <Section
      title={t("hotel.rooms")}
      aside={
        <Can screen={SCREEN_ROOMS} action="define">
          <Button size="small" icon="add" onClick={() => setOpen(true)} disabled={!types.data?.length}>{t("common.add")}</Button>
        </Can>
      }
      flush
    >
      <div className="grid-filter">
        <SelectField label={t("hotel.roomType")} value={filter} onChange={(e) => setFilter(e.target.value)}>
          <option value="">{t("common.all")}</option>
          {(types.data ?? []).map((rt) => (
            <option key={rt.id} value={rt.id}>{rt.code} · {rt.name}</option>
          ))}
        </SelectField>
      </div>
      <ProblemAlert error={rooms.error} />
      <DataGrid<RoomView>
        label={t("hotel.rooms")}
        rows={rooms.data}
        loading={rooms.loading}
        rowKey={(x) => x.id}
        columns={[
          { key: "no", header: t("hotel.room.number"), cell: (x) => x.number },
          { key: "floor", header: t("hotel.room.floor"), align: "end", cell: (x) => x.floor },
          { key: "type", header: t("hotel.roomType"), cell: (x) => typeName(x.roomTypeId) },
          { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
          { key: "active", header: t("common.active"), cell: (x) => <StatusBadge status={x.active ? "Active" : "Inactive"} /> },
          {
            key: "actions",
            header: <span className="visually-hidden">{t("common.operations")}</span>,
            className: "actions",
            cell: (x) => <RoomRowActions room={x} onChanged={() => rooms.reload()} />,
          },
        ]}
      />
      <OperationDialog open={open} title={t("hotel.room.define")} onClose={() => setOpen(false)}>
        <RoomForm roomTypes={types.data ?? []} onCancel={() => setOpen(false)} onDone={() => { setOpen(false); rooms.reload(); }} />
      </OperationDialog>
    </Section>
  );
}

function InventoryContent() {
  const { t } = useI18n();
  return (
    <Page title={t("screen.hotel.room_types")}>
      <RoomTypesSection />
      <RoomsSection />
    </Page>
  );
}

export function InventoryPage() {
  return (
    <ScreenGuard screen={SCREEN_ROOM_TYPES}>
      <InventoryContent />
    </ScreenGuard>
  );
}
