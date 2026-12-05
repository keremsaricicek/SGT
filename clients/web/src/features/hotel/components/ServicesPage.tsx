"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { CURRENCIES } from "@/shared/format/decimal";
import { formatDateTime, localInputToIso, todayLocal } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHotelService } from "../api/hotelService";
import type { ServiceBookingView, ServiceResourceView } from "../api/hotelService";
import { useServiceBookings, useServiceResources } from "../hooks/useHotel";
import { SCREEN_SERVICES } from "./screens";

export const SERVICE_KINDS = ["Spa", "MeetingRoom"] as const;

function ResourceForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [kind, setKind] = useState<string>(SERVICE_KINDS[0]);
  const [currency, setCurrency] = useState("TRY");
  const [hourlyRate, setHourlyRate] = useState("");
  const [taxRate, setTaxRate] = useState("");
  const resourceId = useRequestId(JSON.stringify([code, name, kind, currency, hourlyRate, taxRate]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        code.trim() && name.trim() && hourlyRate.trim() && taxRate.trim()
          ? (api) =>
              createHotelService(api).defineServiceResource({
                resourceId,
                code: code.trim(),
                name: name.trim(),
                kind,
                currency,
                hourlyRate: hourlyRate.trim(),
                taxRatePercent: taxRate.trim(),
                reasonCode,
              })
          : null
      }
    >
      <TextField label={t("hotel.roomType.code")} value={code} onChange={(e) => setCode(e.target.value)} required />
      <TextField label={t("common.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <SelectField label={t("hotel.service.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {SERVICE_KINDS.map((k) => (
          <option key={k} value={k}>{label(t, `hotel.service.kind.${k}`)}</option>
        ))}
      </SelectField>
      <SelectField label={t("common.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)} required>
        {CURRENCIES.map((c) => (
          <option key={c}>{c}</option>
        ))}
      </SelectField>
      <TextField label={t("hotel.service.hourlyRate")} inputMode="decimal" value={hourlyRate} onChange={(e) => setHourlyRate(e.target.value)} required />
      <TextField label={t("hotel.taxRate")} inputMode="decimal" value={taxRate} onChange={(e) => setTaxRate(e.target.value)} required />
    </OperationForm>
  );
}

function BookingForm({ resources, resourceId: initial, onCancel, onDone }: { resources: readonly ServiceResourceView[]; resourceId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [resourceId, setResourceId] = useState(initial || resources[0]?.id || "");
  const [start, setStart] = useState(`${todayLocal()}T09:00`);
  const [end, setEnd] = useState(`${todayLocal()}T10:00`);
  const [reservationId, setReservationId] = useState("");
  const bookingId = useRequestId(JSON.stringify([resourceId, start, end, reservationId]));
  return (
    <OperationForm
      submitLabel={t("hotel.service.book")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const startIso = localInputToIso(start);
        const endIso = localInputToIso(end);
        return resourceId && startIso && endIso
          ? (api) =>
              createHotelService(api).bookService({ bookingId, resourceId, start: startIso, end: endIso, reservationId: reservationId.trim() || null, reasonCode })
          : null;
      }}
    >
      <SelectField label={t("hotel.service.resource")} value={resourceId} onChange={(e) => setResourceId(e.target.value)} required>
        {resources.map((r) => (
          <option key={r.id} value={r.id}>{r.code} · {r.name}</option>
        ))}
      </SelectField>
      <TextField label={t("common.from")} type="datetime-local" value={start} onChange={(e) => setStart(e.target.value)} required />
      <TextField label={t("common.to")} type="datetime-local" value={end} onChange={(e) => setEnd(e.target.value)} required />
      <TextField label={t("hotel.service.reservationId")} value={reservationId} onChange={(e) => setReservationId(e.target.value)} autoComplete="off" />
    </OperationForm>
  );
}

function ServicesContent() {
  const { t, locale } = useI18n();
  const resources = useServiceResources();
  const [resourceId, setResourceId] = useState("");
  const [from, setFrom] = useState(todayLocal());
  const [to, setTo] = useState(todayLocal());
  const [token, setToken] = useState(0);
  const [dialog, setDialog] = useState<"resource" | "booking" | null>(null);
  const list = useServiceBookings(resourceId, from, to, token);
  const reload = () => setToken((n) => n + 1);
  const resourceName = (id: string) => resources.data?.find((r) => r.id === id)?.name ?? id.slice(0, 8);
  return (
    <Page
      title={t("screen.hotel.services")}
      actions={
        <>
          <Can screen={SCREEN_SERVICES} action="define">
            <Button size="small" icon="add" onClick={() => setDialog("resource")}>{t("hotel.service.define")}</Button>
          </Can>
          <Can screen={SCREEN_SERVICES} action="book">
            <Button size="small" icon="add" onClick={() => setDialog("booking")} disabled={!resources.data?.length}>{t("hotel.service.book")}</Button>
          </Can>
        </>
      }
    >
      <ProblemAlert error={resources.error ?? list.error} />
      <Section flush title={t("hotel.service.resources")}>
        <DataGrid<ServiceResourceView>
          label={t("hotel.service.resources")}
          rows={resources.data}
          loading={resources.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "code", header: t("hotel.roomType.code"), cell: (x) => x.code },
            { key: "name", header: t("common.name"), cell: (x) => x.name },
            { key: "kind", header: t("hotel.service.kind"), cell: (x) => label(t, `hotel.service.kind.${x.kind}`) },
            { key: "rate", header: t("hotel.service.hourlyRate"), align: "end", cell: (x) => <><span className="muted">{x.currency}</span> <Amount value={x.hourlyRate} /></> },
          ]}
        />
      </Section>
      <Section flush title={t("hotel.service.bookings")}>
        <div className="grid-filter">
          <SelectField label={t("hotel.service.resource")} value={resourceId} onChange={(e) => setResourceId(e.target.value)} required>
            <option value="">{t("common.select")}</option>
            {(resources.data ?? []).map((r) => (
              <option key={r.id} value={r.id}>{r.code} · {r.name}</option>
            ))}
          </SelectField>
          <TextField label={t("common.from")} type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
          <TextField label={t("common.to")} type="date" value={to} onChange={(e) => setTo(e.target.value)} />
        </div>
        <DataGrid<ServiceBookingView>
          label={t("hotel.service.bookings")}
          rows={resourceId ? list.items : []}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "resource", header: t("hotel.service.resource"), cell: (x) => resourceName(x.resourceId) },
            { key: "start", header: t("hotel.service.start"), cell: (x) => formatDateTime(locale, x.start) },
            { key: "end", header: t("hotel.service.end"), cell: (x) => formatDateTime(locale, x.end) },
            { key: "price", header: t("common.amount"), align: "end", cell: (x) => <><span className="muted">{x.currency}</span> <Amount value={x.price} /></> },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) =>
                x.status === "Booked" ? (
                  <Can screen={SCREEN_SERVICES} action="complete">
                    <span className="row-actions">
                      <ActionButton label={t("hotel.service.complete")} call={(rc) => (api) => createHotelService(api).completeBooking(x.id, rc)} onDone={reload} />
                      <ActionButton label={t("common.cancel")} call={(rc) => (api) => createHotelService(api).cancelBooking(x.id, rc)} onDone={reload} />
                    </span>
                  </Can>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={dialog === "resource"} title={t("hotel.service.define")} onClose={() => setDialog(null)}>
        <ResourceForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); resources.reload(); }} />
      </OperationDialog>
      <OperationDialog open={dialog === "booking"} title={t("hotel.service.book")} onClose={() => setDialog(null)}>
        <BookingForm resources={resources.data ?? []} resourceId={resourceId} onCancel={() => setDialog(null)} onDone={() => { setDialog(null); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function ServicesPage() {
  return (
    <ScreenGuard screen={SCREEN_SERVICES}>
      <ServicesContent />
    </ScreenGuard>
  );
}
