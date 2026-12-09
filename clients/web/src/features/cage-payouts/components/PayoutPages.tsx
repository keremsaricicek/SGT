"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useMyShift } from "@/shared/cage/useMyShift";
import { ShiftSelectField } from "@/shared/cage/ShiftSelectField";
import { formatDateTime } from "@/shared/format/format";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { label } from "@/shared/i18n/dynamicLabel";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createPayoutsService, PAYOUT_STATUSES, STAFF_KINDS } from "../api/payoutsService";
import type { HotelCashView, StaffPayoutView } from "../api/payoutsService";

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function StatusFilter({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  const { t } = useI18n();
  return (
    <div className="grid-filter">
      <SelectField label={t("common.status")} value={value} onChange={(e) => onChange(e.target.value)}>
        <option value="">{t("common.all")}</option>
        {PAYOUT_STATUSES.map((s) => (
          <option key={s} value={s}>
            {t(`status.${s}`)}
          </option>
        ))}
      </SelectField>
    </div>
  );
}

/** Personel ödemesi uygulama: nakitse açık vardiyaya bağlanır, banka ödemesinde vardiya gerekmez. */
function StaffApplyForm({ payout, onCancel, onDone }: { payout: StaffPayoutView; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const mine = useMyShift();
  const [method, setMethod] = useState<"Cash" | "Bank">("Cash");
  const [shiftId, setShiftId] = useState(mine.shiftId ?? "");
  return (
    <OperationForm
      submitLabel={t("payouts.staff.apply")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        if (method === "Cash") {
          return GUID.test(shiftId) ? (api) => createPayoutsService(api).applyStaffPayout(payout.id, "Cash", shiftId, reasonCode) : null;
        }
        return (api) => createPayoutsService(api).applyStaffPayout(payout.id, "Bank", null, reasonCode);
      }}
    >
      <p className="span-all">
        <span className="muted">{payout.currency}</span> <Amount value={payout.amount} />
      </p>
      <SelectField label={t("payouts.method")} value={method} onChange={(e) => setMethod(e.target.value as "Cash" | "Bank")} required>
        <option value="Cash">{t("payouts.method.cash")}</option>
        <option value="Bank">{t("payouts.method.bank")}</option>
      </SelectField>
      {method === "Cash" ? <ShiftSelectField value={shiftId} onChange={setShiftId} /> : <p className="info-note span-all">{t("payouts.bankHint")}</p>}
    </OperationForm>
  );
}

/** Otel tahsilatı kasaya: yalnız açık vardiyaya uygulanır (nakit çekmeceye girer). */
function HotelCashApplyForm({ movement, onCancel, onDone }: { movement: HotelCashView; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const mine = useMyShift();
  const [shiftId, setShiftId] = useState(mine.shiftId ?? "");
  return (
    <OperationForm
      submitLabel={t("payouts.hotelCash.apply")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (GUID.test(shiftId) ? (api) => createPayoutsService(api).applyHotelCash(movement.id, shiftId, reasonCode) : null)}
    >
      <p className="span-all">
        <span className="muted">{movement.currency}</span> <Amount value={movement.amount} />
      </p>
      <p className="info-note span-all">{t("payouts.hotelCash.hint")}</p>
      <ShiftSelectField value={shiftId} onChange={setShiftId} />
    </OperationForm>
  );
}

function StaffPayoutsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<StaffPayoutView | null>(null);
  const list = useCursorList<StaffPayoutView>(`staff-payouts?${status}#${token}`, (api, cursor) =>
    createPayoutsService(api)
      .staffPayouts(status, cursor)
      .then((page) => ({ items: page.items.filter((p) => (STAFF_KINDS as readonly string[]).includes(p.kind)), nextCursor: page.nextCursor })),
  );
  const reload = () => setToken((n) => n + 1);
  return (
    <Page title={t("payouts.staff.title")} meta={list.items ? t("common.records", { count: list.items.length }) : null} actions={<Button icon="refresh" onClick={reload}>{t("common.refresh")}</Button>}>
      <ProblemAlert error={list.error} />
      <Section flush>
        <StatusFilter value={status} onChange={setStatus} />
        <DataGrid<StaffPayoutView>
          label={t("payouts.staff.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(p) => p.id}
          columns={[
            { key: "kind", header: t("payouts.kind"), cell: (p) => label(t, `payouts.kind.${p.kind}`) },
            { key: "amount", header: t("common.amount"), align: "end", cell: (p) => <><span className="muted">{p.currency}</span> <Amount value={p.amount} /></> },
            { key: "status", header: t("common.status"), cell: (p) => <StatusBadge status={p.status} /> },
            { key: "method", header: t("payouts.method"), cell: (p) => (p.method ? label(t, `payouts.method.${p.method.toLowerCase()}`) : "—") },
            { key: "occurred", header: t("payouts.occurredAt"), cell: (p) => formatDateTime(locale, p.occurredAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (p) => (p.status === "Pending" && policy.can("cage.staff_payouts", "apply") ? <Button size="small" onClick={() => setActive(p)}>{t("payouts.staff.apply")}</Button> : null),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={t("payouts.staff.apply")} onClose={() => setActive(null)}>
        {active ? <StaffApplyForm payout={active} onCancel={() => setActive(null)} onDone={() => { setActive(null); reload(); }} /> : null}
      </OperationDialog>
    </Page>
  );
}

function HotelCashContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<HotelCashView | null>(null);
  const list = useCursorList<HotelCashView>(`hotel-cash?${status}#${token}`, (api, cursor) => createPayoutsService(api).hotelCash(status, cursor));
  const reload = () => setToken((n) => n + 1);
  return (
    <Page title={t("payouts.hotelCash.title")} meta={list.items ? t("common.records", { count: list.items.length }) : null} actions={<Button icon="refresh" onClick={reload}>{t("common.refresh")}</Button>}>
      <ProblemAlert error={list.error} />
      <Section flush>
        <StatusFilter value={status} onChange={setStatus} />
        <DataGrid<HotelCashView>
          label={t("payouts.hotelCash.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(m) => m.id}
          columns={[
            { key: "kind", header: t("payouts.kind"), cell: (m) => `${label(t, `payouts.hotelCash.kind.${m.kind}`)}${m.isDeposit ? ` · ${t("payouts.hotelCash.deposit")}` : ""}` },
            { key: "amount", header: t("common.amount"), align: "end", cell: (m) => <><span className="muted">{m.currency}</span> <Amount value={m.amount} /></> },
            { key: "status", header: t("common.status"), cell: (m) => <StatusBadge status={m.status} /> },
            { key: "error", header: t("payouts.errorCode"), cell: (m) => m.errorCode ?? "—" },
            { key: "occurred", header: t("payouts.occurredAt"), cell: (m) => formatDateTime(locale, m.occurredAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (m) => (m.status === "Pending" && policy.can("cage.hotel_cash", "apply") ? <Button size="small" onClick={() => setActive(m)}>{t("payouts.hotelCash.apply")}</Button> : null),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={t("payouts.hotelCash.apply")} onClose={() => setActive(null)}>
        {active ? <HotelCashApplyForm movement={active} onCancel={() => setActive(null)} onDone={() => { setActive(null); reload(); }} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function StaffPayoutsPage() {
  return (
    <ScreenGuard screen="cage.staff_payouts">
      <StaffPayoutsContent />
    </ScreenGuard>
  );
}

export function HotelCashPage() {
  return (
    <ScreenGuard screen="cage.hotel_cash">
      <HotelCashContent />
    </ScreenGuard>
  );
}
