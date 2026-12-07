"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { parsePositiveAmount } from "@/shared/format/decimal";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { AmountField } from "@/shared/ui/MoneyFields";
import { OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHotelFrontOfficeService, PACKAGE_COMPONENT_KINDS } from "../api/hotelFrontOfficeService";
import type { PackageComponentRequest, PackageView } from "../api/hotelFrontOfficeService";
import { useRoomTypes } from "../hooks/useHotel";
import { usePackages } from "../hooks/useFrontOffice";
import { DialogButton } from "./DialogButton";
import type { DialogContext } from "./DialogButton";
import { GuestSearchField } from "./GuestSearchField";
import { nightCount } from "./ReservationsPage";
import { SCREEN_PACKAGES, SCREEN_RESERVATIONS } from "./screens";

interface ComponentDraft {
  readonly key: number;
  readonly kind: string;
  readonly description: string;
  readonly amount: string;
  readonly tax: string;
}

let componentKey = 0;
const newComponent = (): ComponentDraft => ({ key: ++componentKey, kind: "FoodBeverage", description: "", amount: "", tax: "0" });

/** Paket tanımı: oda tipi ve gecelik oda ücreti, ek bileşenler (yiyecek, SPA, toplantı, çamaşır, diğer). */
function DefinePackageForm({ ctx }: { ctx: DialogContext }) {
  const { t } = useI18n();
  const types = useRoomTypes();
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [roomTypeId, setRoomTypeId] = useState("");
  const [roomAmount, setRoomAmount] = useState("");
  const [components, setComponents] = useState<ComponentDraft[]>([]);
  const packageId = useRequestId(JSON.stringify([code, name, roomTypeId, roomAmount, components]));
  const update = (key: number, patch: Partial<ComponentDraft>) => setComponents((prev) => prev.map((c) => (c.key === key ? { ...c, ...patch } : c)));
  return (
    <OperationForm
      submitLabel={t("hotel.package.define")}
      onCancel={ctx.close}
      onDone={() => {
        ctx.close();
        ctx.changed();
      }}
      build={(reasonCode) => {
        const amount = parsePositiveAmount(roomAmount);
        if (!code.trim() || !name.trim() || !roomTypeId || amount === null) return null;
        const parsed: PackageComponentRequest[] = [];
        for (const c of components) {
          const perNight = parsePositiveAmount(c.amount);
          const tax = Number(c.tax.replace(",", "."));
          if (!c.description.trim() || perNight === null || !Number.isFinite(tax) || tax < 0) return null;
          parsed.push({ kind: c.kind, description: c.description.trim(), amountPerNight: perNight, taxRatePercent: String(tax) });
        }
        return (api) =>
          createHotelFrontOfficeService(api).definePackage({ packageId, code: code.trim(), name: name.trim(), roomTypeId, roomAmountPerNight: amount, components: parsed, reasonCode });
      }}
    >
      <TextField label={t("hotel.package.code")} value={code} onChange={(e) => setCode(e.target.value)} required />
      <TextField label={t("common.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <SelectField label={t("hotel.roomType")} value={roomTypeId} onChange={(e) => setRoomTypeId(e.target.value)} required>
        <option value="">{t("common.select")}</option>
        {(types.data ?? []).map((rt) => (
          <option key={rt.id} value={rt.id}>{rt.code} · {rt.name}</option>
        ))}
      </SelectField>
      <AmountField label={t("hotel.package.roomAmount")} value={roomAmount} onChange={setRoomAmount} />
      {components.map((c) => (
        <div key={c.key} className="span-all grid-filter">
          <SelectField label={t("hotel.package.component")} value={c.kind} onChange={(e) => update(c.key, { kind: e.target.value })} required>
            {PACKAGE_COMPONENT_KINDS.map((k) => (
              <option key={k} value={k}>{label(t, `hotel.folio.kind.${k}`)}</option>
            ))}
          </SelectField>
          <TextField label={t("common.note")} value={c.description} onChange={(e) => update(c.key, { description: e.target.value })} required />
          <TextField label={t("hotel.package.componentAmount")} inputMode="decimal" value={c.amount} onChange={(e) => update(c.key, { amount: e.target.value })} required />
          <TextField label={t("hotel.taxRate")} inputMode="decimal" value={c.tax} onChange={(e) => update(c.key, { tax: e.target.value })} required />
          <Button size="small" onClick={() => setComponents((prev) => prev.filter((x) => x.key !== c.key))}>{t("hotel.group.removeLine")}</Button>
        </div>
      ))}
      <div className="span-all">
        <Button size="small" icon="add" onClick={() => setComponents((prev) => [...prev, newComponent()])}>{t("hotel.package.addComponent")}</Button>
      </div>
    </OperationForm>
  );
}

/** Paket rezervasyonu: paket kodu ve tarihlerle konaklama açılır; paket bileşenleri folyoya işlenir. */
function PackageReservationForm({ pkg, ctx }: { pkg: PackageView; ctx: DialogContext }) {
  const { t } = useI18n();
  const [arrival, setArrival] = useState("");
  const [departure, setDeparture] = useState("");
  const [adults, setAdults] = useState("1");
  const [guestId, setGuestId] = useState<string | null>(null);
  const reservationId = useRequestId(JSON.stringify([pkg.id, arrival, departure, adults, guestId]));
  const nights = nightCount(arrival, departure);
  return (
    <OperationForm
      submitLabel={t("hotel.package.reserve")}
      onCancel={ctx.close}
      onDone={() => {
        ctx.close();
        ctx.changed();
      }}
      build={(reasonCode) =>
        nights !== null && Number(adults) > 0
          ? (api) =>
              createHotelFrontOfficeService(api).packageReservation({
                reservationId,
                packageId: pkg.id,
                arrival,
                departure,
                adults: Number(adults),
                guestId,
                reasonCode,
              })
          : null
      }
    >
      <TextField label={t("hotel.reservation.arrival")} type="date" value={arrival} onChange={(e) => setArrival(e.target.value)} required />
      <TextField label={t("hotel.reservation.departure")} type="date" value={departure} onChange={(e) => setDeparture(e.target.value)} required />
      <TextField label={t("hotel.reservation.adults")} inputMode="numeric" value={adults} onChange={(e) => setAdults(e.target.value)} required />
      <p className="span-all muted">{nights !== null ? t("hotel.reservation.nights", { count: nights }) : t("hotel.reservation.badDates")}</p>
      <GuestSearchField value={guestId} onChange={setGuestId} />
    </OperationForm>
  );
}

function PackagesContent() {
  const { t } = useI18n();
  const packages = usePackages();
  const types = useRoomTypes();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const selected = (packages.data ?? []).find((p) => p.id === selectedId) ?? null;
  const typeCode = (id: string) => types.data?.find((x) => x.id === id)?.code ?? "—";
  const reload = () => packages.reload();
  return (
    <Page
      title={t("screen.hotel.packages")}
      meta={packages.data ? t("common.records", { count: packages.data.length }) : null}
      actions={
        <Can screen={SCREEN_PACKAGES} action="define">
          <DialogButton label={t("hotel.package.define")} icon="add" variant="primary" onChanged={reload}>
            {(ctx) => <DefinePackageForm ctx={ctx} />}
          </DialogButton>
        </Can>
      }>
      <ProblemAlert error={packages.error ?? types.error} />
      <Section flush>
        <DataGrid<PackageView>
          label={t("screen.hotel.packages")}
          rows={packages.data}
          loading={packages.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "code", header: t("hotel.package.code"), cell: (x) => x.code },
            { key: "name", header: t("common.name"), cell: (x) => x.name },
            { key: "type", header: t("hotel.roomType"), cell: (x) => typeCode(x.roomTypeId) },
            { key: "room", header: t("hotel.package.roomAmount"), align: "end", cell: (x) => <Amount value={x.roomAmountPerNight} /> },
            { key: "total", header: t("hotel.package.totalPerNight"), align: "end", cell: (x) => <Amount value={x.totalPerNight} /> },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.active ? "Active" : "Inactive"} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => (
                <span className="row-actions">
                  <Button size="small" onClick={() => setSelectedId(x.id)}>{t("common.details")}</Button>
                  <Can screen={SCREEN_RESERVATIONS} action="create">
                    {x.active ? <DialogButton label={t("hotel.package.reserve")} onChanged={reload}>{(ctx) => <PackageReservationForm pkg={x} ctx={ctx} />}</DialogButton> : null}
                  </Can>
                  <Can screen={SCREEN_PACKAGES} action="deactivate">
                    {x.active ? <ActionButton label={t("hotel.deactivate")} call={(rc) => (api) => createHotelFrontOfficeService(api).deactivatePackage(x.id, rc)} onDone={reload} /> : null}
                  </Can>
                </span>
              ),
            },
          ]}
        />
      </Section>
      {selected ? (
        <Section title={`${selected.code} · ${selected.name}`} flush>
          <DataGrid
            label={t("hotel.package.components")}
            rows={selected.components}
            density="compact"
            rowKey={(c) => `${c.kind}-${c.description}`}
            columns={[
              { key: "kind", header: t("hotel.package.component"), cell: (c) => label(t, `hotel.folio.kind.${c.kind}`) },
              { key: "desc", header: t("common.note"), cell: (c) => c.description },
              { key: "amount", header: t("hotel.package.componentAmount"), align: "end", cell: (c) => <Amount value={c.amountPerNight} /> },
              { key: "tax", header: t("hotel.taxRate"), align: "end", cell: (c) => `%${c.taxRatePercent}` },
            ]}
          />
        </Section>
      ) : null}
    </Page>
  );
}

export function PackagesPage() {
  return (
    <ScreenGuard screen={SCREEN_PACKAGES}>
      <PackagesContent />
    </ScreenGuard>
  );
}

