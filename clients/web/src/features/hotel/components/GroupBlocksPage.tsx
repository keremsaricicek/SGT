"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHotelFrontOfficeService } from "../api/hotelFrontOfficeService";
import type { BlockLineView, GroupBlockView } from "../api/hotelFrontOfficeService";
import { useRoomTypes } from "../hooks/useHotel";
import { useGroupBlocks } from "../hooks/useFrontOffice";
import { DialogButton } from "./DialogButton";
import { DefineGroupBlockForm, GroupPaymentForm, PickupForm, TransferForm } from "./GroupForms";
import { SCREEN_GROUPS } from "./screens";

/** Grup blok ekranı: blok listesi, seçili bloğun satırları ve işlemleri (oda ekle, aktar, tahsilat, kapat). */
function GroupsContent() {
  const { t, locale } = useI18n();
  const blocks = useGroupBlocks();
  const types = useRoomTypes();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const selected = (blocks.data ?? []).find((b) => b.id === selectedId) ?? null;
  const typeCode = (id: string) => types.data?.find((x) => x.id === id)?.code ?? "—";
  const reload = () => blocks.reload();

  return (
    <Page
      title={t("screen.hotel.groups")}
      meta={blocks.data ? t("common.records", { count: blocks.data.length }) : null}
      actions={
        <Can screen={SCREEN_GROUPS} action="define">
          <DialogButton label={t("hotel.group.define")} icon="add" variant="primary" onChanged={reload}>
            {(ctx) => <DefineGroupBlockForm ctx={ctx} />}
          </DialogButton>
        </Can>
      }>
      <ProblemAlert error={blocks.error ?? types.error} />
      <Section flush>
        <DataGrid<GroupBlockView>
          label={t("screen.hotel.groups")}
          rows={blocks.data}
          loading={blocks.loading}
          rowKey={(x) => x.id}
          rowClassName={(x) => (x.id === selectedId ? "row-selected" : undefined)}
          columns={[
            { key: "code", header: t("hotel.group.code"), cell: (x) => x.code },
            { key: "name", header: t("common.name"), cell: (x) => x.name },
            { key: "range", header: `${t("hotel.reservation.arrival")} – ${t("hotel.reservation.departure")}`, cell: (x) => `${formatDate(locale, x.arrival)} – ${formatDate(locale, x.departure)}` },
            { key: "cutOff", header: t("hotel.group.cutOff"), cell: (x) => formatDate(locale, x.cutOffDate) },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => <Button size="small" onClick={() => setSelectedId(x.id)}>{t("common.details")}</Button>,
            },
          ]}
        />
      </Section>
      {selected ? <BlockDetail block={selected} typeCode={typeCode} onChanged={reload} /> : null}
    </Page>
  );
}

function BlockDetail({ block, typeCode, onChanged }: { block: GroupBlockView; typeCode: (id: string) => string; onChanged: () => void }) {
  const { t } = useI18n();
  const open = block.status === "Active";
  return (
    <Section
      title={`${block.code} · ${block.name}`}
      aside={<StatusBadge status={block.status} />}>
      <dl className="props">
        <div>
          <dt>{t("hotel.group.masterBalance")}</dt>
          <dd><span className="muted">{block.currency}</span> <Amount value={block.masterBalance} /></dd>
        </div>
      </dl>
      <DataGrid<BlockLineView>
        label={t("hotel.group.lines")}
        rows={block.lines}
        density="compact"
        rowKey={(x) => x.roomTypeId}
        columns={[
          { key: "type", header: t("hotel.roomType"), cell: (x) => typeCode(x.roomTypeId) },
          { key: "rooms", header: t("hotel.group.rooms"), align: "end", cell: (x) => x.rooms },
          { key: "picked", header: t("hotel.group.pickedUp"), align: "end", cell: (x) => x.pickedUp },
          { key: "rate", header: t("hotel.group.nightlyRate"), align: "end", cell: (x) => <Amount value={x.nightlyRate} /> },
        ]}
      />
      <div className="toolbar-actions">
        <Can screen={SCREEN_GROUPS} action="pickup">
          {open ? (
            <DialogButton label={t("hotel.group.pickup")} onChanged={onChanged}>{(ctx) => <PickupForm block={block} ctx={ctx} />}</DialogButton>
          ) : null}
        </Can>
        <Can screen={SCREEN_GROUPS} action="transfer">
          {open ? (
            <DialogButton label={t("hotel.group.transfer")} onChanged={onChanged}>{(ctx) => <TransferForm block={block} ctx={ctx} />}</DialogButton>
          ) : null}
        </Can>
        <Can screen={SCREEN_GROUPS} action="pay">
          {open ? (
            <DialogButton label={t("hotel.group.pay")} onChanged={onChanged}>{(ctx) => <GroupPaymentForm block={block} ctx={ctx} />}</DialogButton>
          ) : null}
        </Can>
        <Can screen={SCREEN_GROUPS} action="close">
          {open ? (
            <>
              <ActionButton label={t("hotel.group.close")} call={(rc) => (api) => createHotelFrontOfficeService(api).closeGroupBlock(block.id, { cancel: false, reasonCode: rc })} onDone={onChanged} />
              <ActionButton label={t("hotel.group.cancelBlock")} variant="danger" call={(rc) => (api) => createHotelFrontOfficeService(api).closeGroupBlock(block.id, { cancel: true, reasonCode: rc })} onDone={onChanged} />
            </>
          ) : null}
        </Can>
      </div>
    </Section>
  );
}

export function GroupBlocksPage() {
  return (
    <ScreenGuard screen={SCREEN_GROUPS}>
      <GroupsContent />
    </ScreenGuard>
  );
}

