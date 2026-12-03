"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useMyShift } from "@/shared/cage/useMyShift";
import { parsePositiveAmount } from "@/shared/format/decimal";
import { formatDate, formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PlayerLookupField } from "@/shared/lookup/PlayerLookupField";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { AmountField, CurrencyField, InstrumentField } from "@/shared/ui/MoneyFields";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { Marker } from "../api/markersService";
import { MARKER_STATUSES, createMarkersService } from "../api/markersService";
import { useMarkers } from "../hooks/useMarkers";

const SCREEN_FOLLOW = "marker.follow";
const SCREEN_ISSUE = "marker.issue";
const SCREEN_REPAYMENT = "marker.repayment";
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const CASH_OR_CHIPS = ["Cash", "Chips", "Plaque"] as const;

type Active = "request" | { readonly mode: "decide" | "repay"; readonly marker: Marker } | null;

function RequestForm({ defaultShiftId, onCancel, onDone }: { defaultShiftId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [playerId, setPlayerId] = useState("");
  const [shiftId, setShiftId] = useState(defaultShiftId);
  const [currency, setCurrency] = useState("TRY");
  const [amount, setAmount] = useState("");
  const [dueDate, setDueDate] = useState("");
  const [note, setNote] = useState("");
  const requestId = useRequestId(JSON.stringify([playerId, shiftId, currency, amount, dueDate, note]));
  return (
    <OperationForm
      submitLabel={t("markers.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        if (!value || !playerId || !dueDate || !GUID.test(shiftId.trim())) return null;
        return (api) =>
          createMarkersService(api).request({ requestId, playerId, shiftId: shiftId.trim(), currency, amount: value, dueDate, note: note.trim() || null, reasonCode });
      }}
    >
      <PlayerLookupField value={playerId} onChange={setPlayerId} />
      <TextField label={t("common.shift")} value={shiftId} onChange={(e) => setShiftId(e.target.value)} required className="span-all" />
      <CurrencyField value={currency} onChange={setCurrency} />
      <AmountField value={amount} onChange={setAmount} />
      <TextField label={t("markers.dueDate")} type="date" value={dueDate} onChange={(e) => setDueDate(e.target.value)} required />
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} className="span-all" />
    </OperationForm>
  );
}

function RepayForm({ marker, defaultShiftId, onCancel, onDone }: { marker: Marker; defaultShiftId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [shiftId, setShiftId] = useState(defaultShiftId);
  const [instrument, setInstrument] = useState("Cash");
  const [amount, setAmount] = useState("");
  const repaymentId = useRequestId(JSON.stringify([marker.id, shiftId, instrument, amount]));
  return (
    <OperationForm
      submitLabel={t("markers.repay")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        if (!value || !GUID.test(shiftId.trim())) return null;
        return (api) => createMarkersService(api).repay(marker.id, { repaymentId, shiftId: shiftId.trim(), instrument: instrument as "Cash", amount: value, reasonCode });
      }}
    >
      <p className="span-all">
        {t("markers.outstanding")}: {marker.currency} <Amount value={marker.outstanding} />
      </p>
      <TextField label={t("common.shift")} value={shiftId} onChange={(e) => setShiftId(e.target.value)} required className="span-all" />
      <InstrumentField value={instrument} onChange={setInstrument} options={CASH_OR_CHIPS} />
      <AmountField value={amount} onChange={setAmount} />
    </OperationForm>
  );
}

function MarkersContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<Active>(null);
  const list = useMarkers(status, token);
  const mine = useMyShift();
  const close = () => setActive(null);
  const done = () => {
    close();
    setToken((n) => n + 1);
  };
  const title = active === "request" ? t("markers.request") : active?.mode === "repay" ? t("markers.repay") : t("common.decision");

  return (
    <Page
      title={t("markers.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_ISSUE} action="request">
            <Button icon="add" onClick={() => setActive("request")}>{t("markers.request")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? mine.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {MARKER_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<Marker>
          label={t("markers.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(m) => m.id}
          columns={[
            { key: "player", header: t("common.player"), cell: (m) => <code>{m.playerId.slice(0, 8)}</code> },
            { key: "currency", header: t("common.currency"), cell: (m) => m.currency },
            { key: "amount", header: t("common.amount"), align: "end", cell: (m) => <Amount value={m.amount} /> },
            { key: "repaid", header: t("markers.repaid"), align: "end", cell: (m) => <Amount value={m.repaid} /> },
            { key: "outstanding", header: t("markers.outstanding"), align: "end", cell: (m) => <Amount value={m.outstanding} /> },
            { key: "due", header: t("markers.dueDate"), cell: (m) => formatDate(locale, m.dueDate) },
            {
              key: "status",
              header: t("common.status"),
              cell: (m) => (
                <>
                  <StatusBadge status={m.status} /> {m.overdue ? <Badge tone="danger">{t("status.Overdue")}</Badge> : null}
                </>
              ),
            },
            { key: "at", header: t("common.requestedAt"), cell: (m) => formatDateTime(locale, m.requestedAt) },
            { key: "note", header: t("common.note"), className: "wrap", cell: (m) => m.note || "—" },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (m) => (
                <>
                  {m.status === "Pending" && policy.can(SCREEN_ISSUE, "approve") ? (
                    <Button size="small" onClick={() => setActive({ mode: "decide", marker: m })}>{t("common.decide")}</Button>
                  ) : null}
                  {m.status === "Open" && policy.can(SCREEN_REPAYMENT, "record") ? (
                    <Button size="small" onClick={() => setActive({ mode: "repay", marker: m })}>{t("markers.repay")}</Button>
                  ) : null}
                </>
              ),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={title} onClose={close}>
        {active === "request" ? <RequestForm defaultShiftId={mine.shiftId ?? ""} onCancel={close} onDone={done} /> : null}
        {active !== null && active !== "request" && active.mode === "repay" ? (
          <RepayForm marker={active.marker} defaultShiftId={mine.shiftId ?? ""} onCancel={close} onDone={done} />
        ) : null}
        {active !== null && active !== "request" && active.mode === "decide" ? (
          <DecisionForm onCancel={close} onDone={done} decide={(approve, reasonCode) => (api) => createMarkersService(api).decide(active.marker.id, approve, reasonCode)} />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function MarkersPage() {
  return (
    <ScreenGuard screen={SCREEN_FOLLOW}>
      <MarkersContent />
    </ScreenGuard>
  );
}
