"use client";

import { useState } from "react";
import { useApi } from "@/shared/api/ApiProvider";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { parsePositiveAmount } from "@/shared/format/decimal";
import { formatDate } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHotelService } from "../api/hotelService";
import type { RatePlanView, RateSeasonView, RoomTypeView, StayQuoteView } from "../api/hotelService";
import { useRatePlans, useRoomTypes } from "../hooks/useHotel";
import { SCREEN_RATE_PLANS } from "./screens";
import { nightCount } from "./ReservationsPage";

function RatePlanForm({ roomTypes, onCancel, onDone }: { roomTypes: readonly RoomTypeView[]; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [roomTypeId, setRoomTypeId] = useState(roomTypes[0]?.id ?? "");
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [baseRate, setBaseRate] = useState("");
  const [minNights, setMinNights] = useState("1");
  const ratePlanId = useRequestId(JSON.stringify([roomTypeId, code, name, baseRate, minNights]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const rate = parsePositiveAmount(baseRate);
        return roomTypeId && code.trim() && name.trim() && rate && Number(minNights) >= 1
          ? (api) =>
              createHotelService(api).defineRatePlan({
                ratePlanId,
                roomTypeId,
                code: code.trim(),
                name: name.trim(),
                baseRate: rate,
                minNights: Number(minNights),
                reasonCode,
              })
          : null;
      }}
    >
      <SelectField label={t("hotel.roomType")} value={roomTypeId} onChange={(e) => setRoomTypeId(e.target.value)} required>
        {roomTypes.map((rt) => (
          <option key={rt.id} value={rt.id}>{rt.code} · {rt.name}</option>
        ))}
      </SelectField>
      <TextField label={t("hotel.ratePlan.code")} value={code} onChange={(e) => setCode(e.target.value)} required />
      <TextField label={t("common.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <TextField label={t("hotel.ratePlan.baseRate")} inputMode="decimal" value={baseRate} onChange={(e) => setBaseRate(e.target.value)} required />
      <TextField label={t("hotel.ratePlan.minNights")} inputMode="numeric" value={minNights} onChange={(e) => setMinNights(e.target.value)} required />
    </OperationForm>
  );
}

function SeasonForm({ ratePlan, onCancel, onDone }: { ratePlan: RatePlanView; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [rate, setRate] = useState("");
  const [minNights, setMinNights] = useState("1");
  const [closedToArrival, setClosedToArrival] = useState(false);
  const [closedToDeparture, setClosedToDeparture] = useState(false);
  const seasonId = useRequestId(JSON.stringify([ratePlan.id, from, to, rate, minNights, closedToArrival, closedToDeparture]));
  return (
    <OperationForm
      submitLabel={t("hotel.ratePlan.addSeason")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(rate);
        return from && to && to > from && value && Number(minNights) >= 1
          ? (api) =>
              createHotelService(api).addRateSeason(ratePlan.id, {
                seasonId,
                from,
                to,
                rate: value,
                minNights: Number(minNights),
                closedToArrival,
                closedToDeparture,
                reasonCode,
              })
          : null;
      }}
    >
      <p className="span-all muted">{t("hotel.ratePlan.seasonHint", { name: ratePlan.name })}</p>
      <TextField label={t("hotel.reservation.arrival")} type="date" value={from} onChange={(e) => setFrom(e.target.value)} required />
      <TextField label={t("hotel.reservation.departure")} type="date" value={to} onChange={(e) => setTo(e.target.value)} required />
      <TextField label={`${t("hotel.ratePlan.rate")} (${ratePlan.currency})`} inputMode="decimal" value={rate} onChange={(e) => setRate(e.target.value)} required />
      <TextField label={t("hotel.ratePlan.minNights")} inputMode="numeric" value={minNights} onChange={(e) => setMinNights(e.target.value)} required />
      <label className="field">
        <span>{t("hotel.ratePlan.closedToArrival")}</span>
        <input type="checkbox" checked={closedToArrival} onChange={(e) => setClosedToArrival(e.target.checked)} />
      </label>
      <label className="field">
        <span>{t("hotel.ratePlan.closedToDeparture")}</span>
        <input type="checkbox" checked={closedToDeparture} onChange={(e) => setClosedToDeparture(e.target.checked)} />
      </label>
    </OperationForm>
  );
}

/** Fiyat teklifi sorgusu: oda tipi, opsiyonel plan ve tarihlerle gece bazlı tutar döner (yazma yok). */
function QuoteForm({ roomTypes }: { roomTypes: readonly RoomTypeView[] }) {
  const { t, locale } = useI18n();
  const runner = useApi();
  const [roomTypeId, setRoomTypeId] = useState("");
  const [ratePlanId, setRatePlanId] = useState("");
  const [arrival, setArrival] = useState("");
  const [departure, setDeparture] = useState("");
  const [quote, setQuote] = useState<StayQuoteView | null>(null);
  const [error, setError] = useState<unknown>(null);
  const plans = useRatePlans(roomTypeId || undefined);
  const nights = nightCount(arrival, departure);
  const activePlans = (plans.data ?? []).filter((p) => p.active);

  const request = async () => {
    if (!roomTypeId || nights === null) return;
    setError(null);
    try {
      setQuote(await runner.run((api) => createHotelService(api).quote(roomTypeId, ratePlanId || null, arrival, departure)));
    } catch (e: unknown) {
      setQuote(null);
      setError(e);
    }
  };

  return (
    <>
      <div className="form-grid">
        <SelectField label={t("hotel.roomType")} value={roomTypeId} onChange={(e) => { setRoomTypeId(e.target.value); setRatePlanId(""); setQuote(null); }} required>
          <option value="">{t("common.select")}</option>
          {roomTypes.map((rt) => (
            <option key={rt.id} value={rt.id}>{rt.code} · {rt.name}</option>
          ))}
        </SelectField>
        <SelectField label={t("hotel.ratePlan")} value={ratePlanId} onChange={(e) => setRatePlanId(e.target.value)}>
          <option value="">{t("hotel.ratePlan.standard")}</option>
          {activePlans.map((p) => (
            <option key={p.id} value={p.id}>{p.code} · {p.name}</option>
          ))}
        </SelectField>
        <TextField label={t("hotel.reservation.arrival")} type="date" value={arrival} onChange={(e) => setArrival(e.target.value)} required />
        <TextField label={t("hotel.reservation.departure")} type="date" value={departure} onChange={(e) => setDeparture(e.target.value)} required />
        <div className="span-all">
          <Button size="small" icon="search" onClick={() => void request()} disabled={!roomTypeId || nights === null}>
            {t("hotel.ratePlan.requestQuote")}
          </Button>
        </div>
      </div>
      {nights === null && arrival && departure ? <p className="field-error">{t("hotel.reservation.badDates")}</p> : null}
      <ProblemAlert error={error} />
      {quote ? (
        <>
          <p>
            {t("hotel.ratePlan.total")}: <Amount value={quote.total} /> <span className="muted">{quote.currency}</span>
          </p>
          <DataGrid<StayQuoteView["nights"][number]>
            label={t("hotel.ratePlan.quoteNights")}
            rows={quote.nights}
            rowKey={(x) => x.night}
            density="compact"
            columns={[
              { key: "night", header: t("common.date"), cell: (x) => formatDate(locale, x.night) },
              { key: "amount", header: t("hotel.ratePlan.rate"), align: "end", cell: (x) => <Amount value={x.amount} /> },
            ]}
          />
        </>
      ) : null}
    </>
  );
}

function SeasonsSection({ plan }: { plan: RatePlanView }) {
  const { t, locale } = useI18n();
  const yesNo = (v: boolean) => (v ? t("common.yes") : t("common.no"));
  return (
    <Section title={`${t("hotel.ratePlan.seasons")} · ${plan.name}`} flush>
      <DataGrid<RateSeasonView>
        label={t("hotel.ratePlan.seasons")}
        rows={plan.seasons}
        rowKey={(x) => x.id}
        columns={[
          { key: "from", header: t("common.from"), cell: (x) => formatDate(locale, x.from) },
          { key: "to", header: t("common.to"), cell: (x) => formatDate(locale, x.to) },
          { key: "rate", header: t("hotel.ratePlan.rate"), align: "end", cell: (x) => <><span className="muted">{plan.currency}</span> <Amount value={x.rate} /></> },
          { key: "min", header: t("hotel.ratePlan.minNights"), align: "end", cell: (x) => x.minNights },
          { key: "cta", header: t("hotel.ratePlan.closedToArrival"), cell: (x) => yesNo(x.closedToArrival) },
          { key: "ctd", header: t("hotel.ratePlan.closedToDeparture"), cell: (x) => yesNo(x.closedToDeparture) },
        ]}
      />
    </Section>
  );
}

function RatePlansContent() {
  const { t } = useI18n();
  const types = useRoomTypes();
  const [filter, setFilter] = useState("");
  const plans = useRatePlans(filter || undefined);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [dialog, setDialog] = useState<"define" | "season" | "quote" | null>(null);
  const selected = plans.data?.find((p) => p.id === selectedId) ?? null;
  const typeCode = (id: string) => types.data?.find((x) => x.id === id)?.code ?? "—";

  return (
    <Page
      title={t("screen.hotel.rate_plans")}
      actions={
        <>
          <Button size="small" icon="search" onClick={() => setDialog("quote")}>{t("hotel.ratePlan.quote")}</Button>
          <Can screen={SCREEN_RATE_PLANS} action="define">
            <Button size="small" icon="add" onClick={() => setDialog("define")} disabled={!types.data?.length}>{t("hotel.ratePlan.define")}</Button>
          </Can>
        </>
      }
    >
      <ProblemAlert error={plans.error ?? types.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("hotel.roomType")} value={filter} onChange={(e) => setFilter(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {(types.data ?? []).map((rt) => (
              <option key={rt.id} value={rt.id}>{rt.code} · {rt.name}</option>
            ))}
          </SelectField>
        </div>
        <DataGrid<RatePlanView>
          label={t("screen.hotel.rate_plans")}
          rows={plans.data}
          loading={plans.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "code", header: t("hotel.ratePlan.code"), cell: (x) => x.code },
            { key: "name", header: t("common.name"), cell: (x) => x.name },
            { key: "type", header: t("hotel.roomType"), cell: (x) => typeCode(x.roomTypeId) },
            { key: "rate", header: t("hotel.ratePlan.baseRate"), align: "end", cell: (x) => <><span className="muted">{x.currency}</span> <Amount value={x.baseRate} /></> },
            { key: "min", header: t("hotel.ratePlan.minNights"), align: "end", cell: (x) => x.minNights },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.active ? "Active" : "Inactive"} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => (
                <span className="row-actions">
                  <Button size="small" onClick={() => setSelectedId(x.id)}>{t("hotel.ratePlan.seasons")}</Button>
                  <Can screen={SCREEN_RATE_PLANS} action="season">
                    <Button size="small" onClick={() => { setSelectedId(x.id); setDialog("season"); }}>{t("hotel.ratePlan.addSeason")}</Button>
                  </Can>
                  <Can screen={SCREEN_RATE_PLANS} action="deactivate">
                    <ActionButton
                      label={x.active ? t("hotel.ratePlan.deactivate") : t("hotel.ratePlan.activate")}
                      title={x.name}
                      call={(rc) => (api) => createHotelService(api).setRatePlanActive(x.id, !x.active, rc)}
                      onDone={() => plans.reload()}
                    />
                  </Can>
                </span>
              ),
            },
          ]}
        />
      </Section>
      {selected ? <SeasonsSection plan={selected} /> : null}
      <OperationDialog open={dialog === "define"} title={t("hotel.ratePlan.define")} onClose={() => setDialog(null)}>
        <RatePlanForm roomTypes={types.data ?? []} onCancel={() => setDialog(null)} onDone={() => { setDialog(null); plans.reload(); }} />
      </OperationDialog>
      {selected ? (
        <OperationDialog open={dialog === "season"} title={t("hotel.ratePlan.addSeason")} onClose={() => setDialog(null)}>
          <SeasonForm ratePlan={selected} onCancel={() => setDialog(null)} onDone={() => { setDialog(null); plans.reload(); }} />
        </OperationDialog>
      ) : null}
      <OperationDialog open={dialog === "quote"} title={t("hotel.ratePlan.quote")} onClose={() => setDialog(null)}>
        <QuoteForm roomTypes={types.data ?? []} />
      </OperationDialog>
    </Page>
  );
}

export function RatePlansPage() {
  return (
    <ScreenGuard screen={SCREEN_RATE_PLANS}>
      <RatePlansContent />
    </ScreenGuard>
  );
}

