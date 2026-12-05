"use client";

import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { DataGrid } from "@/shared/ui/DataGrid";
import { Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHotelService } from "../api/hotelService";
import type { RoomView } from "../api/hotelService";
import { useRoomTypes, useRooms } from "../hooks/useHotel";
import { SCREEN_HOUSEKEEPING } from "./screens";

/** Kat hizmeti panosu: oda durumu (Kirli, Temizleniyor, Temiz, Kontrol edildi, Arızalı) ve geçiş işlemleri. */
function HousekeepingContent() {
  const { t } = useI18n();
  const rooms = useRooms();
  const types = useRoomTypes();
  const typeCode = (id: string) => types.data?.find((x) => x.id === id)?.code ?? id.slice(0, 8);
  const reload = () => rooms.reload();
  return (
    <Page title={t("screen.hotel.housekeeping")}>
      <ProblemAlert error={rooms.error ?? types.error} />
      <Section flush title={t("hotel.housekeeping.board")} aside={rooms.data ? t("common.records", { count: rooms.data.length }) : null}>
        <DataGrid<RoomView>
          label={t("hotel.housekeeping.board")}
          rows={rooms.data}
          loading={rooms.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "no", header: t("hotel.room.number"), cell: (x) => x.number },
            { key: "floor", header: t("hotel.room.floor"), align: "end", cell: (x) => x.floor },
            { key: "type", header: t("hotel.roomType"), cell: (x) => typeCode(x.roomTypeId) },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => (
                <span className="row-actions">
                  <Can screen={SCREEN_HOUSEKEEPING} action="update">
                    {x.status === "Dirty" ? (
                      <ActionButton label={t("hotel.housekeeping.start")} call={(rc) => (api) => createHotelService(api).housekeeping(x.id, "start", rc)} onDone={reload} />
                    ) : null}
                    {x.status === "Cleaning" ? (
                      <ActionButton label={t("hotel.housekeeping.finish")} call={(rc) => (api) => createHotelService(api).housekeeping(x.id, "finish", rc)} onDone={reload} />
                    ) : null}
                  </Can>
                  <Can screen={SCREEN_HOUSEKEEPING} action="inspect">
                    {x.status === "Clean" ? (
                      <ActionButton label={t("hotel.housekeeping.inspect")} call={(rc) => (api) => createHotelService(api).housekeeping(x.id, "inspect", rc)} onDone={reload} />
                    ) : null}
                  </Can>
                </span>
              ),
            },
          ]}
        />
      </Section>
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
