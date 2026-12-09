"use client";

import Link from "next/link";
import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { newRequestId, parsePositiveAmount } from "@/shared/format/decimal";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PlayerLookupField } from "@/shared/lookup/PlayerLookupField";
import { routes } from "@/shared/navigation/routes";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createFbService } from "../api/fbService";
import type { PaymentInput, Tab, TabLine, VoidRequest } from "../api/types";
import { PAYMENT_METHODS } from "../api/types";
import { useMenu, useTab } from "../hooks/useFb";
import { SCREEN_TABS } from "./screens";
import { PaymentCorrectionSection } from "./PaymentCorrectionSection";

interface FormProps {
  readonly onCancel: () => void;
  readonly onDone: () => void;
}

function AddLineForm({ tab, onCancel, onDone }: FormProps & { tab: Tab }) {
  const { t } = useI18n();
  const menu = useMenu(true);
  const items = (menu.data ?? []).filter((i) => i.currency === tab.currency);
  const [menuItemId, setMenuItemId] = useState("");
  const [quantity, setQuantity] = useState("1");
  const selected = menuItemId || items[0]?.id || "";
  const lineId = useRequestId(JSON.stringify([tab.id, selected, quantity]));
  return (
    <OperationForm
      submitLabel={t("fb.tab.addLine")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const count = /^\d+$/.test(quantity.trim()) ? Number(quantity) : 0;
        return selected && count > 0 ? (api) => createFbService(api).addLine(tab.id, { lineId, menuItemId: selected, quantity: count, reasonCode }) : null;
      }}
    >
      <ProblemAlert error={menu.error} />
      <SelectField label={t("fb.tab.item")} value={selected} onChange={(e) => setMenuItemId(e.target.value)} required className="span-all">
        {items.map((i) => (
          <option key={i.id} value={i.id}>
            {i.name} · {i.price} {i.currency}
          </option>
        ))}
      </SelectField>
      <TextField label={t("fb.tab.quantity")} inputMode="numeric" value={quantity} onChange={(e) => setQuantity(e.target.value)} required />
    </OperationForm>
  );
}

function VoidForm({ tab, line, onCancel, onDone }: FormProps & { tab: Tab; line: TabLine }) {
  const { t } = useI18n();
  const [note, setNote] = useState("");
  const requestId = useRequestId(JSON.stringify([tab.id, line.id, note]));
  return (
    <OperationForm
      submitLabel={t("fb.tab.requestVoid")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        note.trim() ? (api) => createFbService(api).requestVoid(tab.id, { requestId, lineId: line.id, note: note.trim(), reasonCode }) : null
      }
    >
      <p className="span-all">
        {line.quantity} × {line.name}
      </p>
      <p className="info-note span-all">{t("fb.tab.voidHint")}</p>
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} required className="span-all" />
    </OperationForm>
  );
}

function PlaceForm({ tab, onCancel, onDone }: FormProps & { tab: Tab }) {
  const { t } = useI18n();
  const [place, setPlace] = useState(tab.place);
  return (
    <OperationForm
      submitLabel={t("fb.tab.assignPlace")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (place.trim() ? (api) => createFbService(api).assignPlace(tab.id, place.trim(), reasonCode) : null)}
    >
      <TextField label={t("fb.tabs.place")} value={place} onChange={(e) => setPlace(e.target.value)} required placeholder={t("fb.tabs.placeHint")} className="span-all" />
    </OperationForm>
  );
}

interface PaymentRow {
  readonly paymentId: string;
  readonly method: string;
  readonly amount: string;
  readonly playerId: string;
  readonly roomReference: string;
}

/** Ödeme satırlarını API biçimine çevirir: nakit tutar, comp oyuncu, oda hesabı oda bilgisi ister. Geçersizse null. */
export function toPayments(rows: readonly PaymentRow[]): PaymentInput[] | null {
  if (rows.length === 0) return null;
  const result: PaymentInput[] = [];
  for (const row of rows) {
    const amount = parsePositiveAmount(row.amount);
    if (!amount) return null;
    if (row.method === "Comp" && !row.playerId) return null;
    if (row.method === "RoomCharge" && !row.roomReference.trim()) return null;
    result.push({
      paymentId: row.paymentId,
      method: row.method,
      amount,
      playerId: row.method === "Comp" ? row.playerId : null,
      roomReference: row.method === "RoomCharge" ? row.roomReference.trim() : null,
    });
  }
  return result;
}

function CloseForm({ tab, onCancel, onDone }: FormProps & { tab: Tab }) {
  const { t } = useI18n();
  const blank = (method: string): PaymentRow => ({ paymentId: newRequestId(), method, amount: "", playerId: tab.playerId ?? "", roomReference: "" });
  const [rows, setRows] = useState<PaymentRow[]>(() => [{ ...blank("Cash"), amount: String(tab.total) }]);
  const patch = (index: number, change: Partial<PaymentRow>) => setRows((r) => r.map((row, i) => (i === index ? { ...row, ...change } : row)));
  return (
    <OperationForm
      submitLabel={t("fb.tab.close")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const payments = toPayments(rows);
        return payments ? (api) => createFbService(api).closeTab(tab.id, payments, reasonCode) : null;
      }}
    >
      <p className="span-all">
        {t("common.total")}: {tab.currency} <Amount value={tab.total} />
      </p>
      <p className="info-note span-all">{t("fb.tab.closeHint")}</p>
      {rows.map((row, index) => (
        <fieldset key={row.paymentId} className="subform span-all">
          <legend>{t("fb.tab.payment", { n: index + 1 })}</legend>
          <div className="form-grid">
            <SelectField label={t("fb.tab.method")} value={row.method} onChange={(e) => patch(index, { method: e.target.value })} required>
              {PAYMENT_METHODS.map((m) => (
                <option key={m} value={m}>
                  {t(`fb.method.${m}`)}
                </option>
              ))}
            </SelectField>
            <TextField label={`${t("common.amount")} (${tab.currency})`} inputMode="decimal" autoComplete="off" value={row.amount} onChange={(e) => patch(index, { amount: e.target.value })} required />
            {row.method === "Comp" ? <PlayerLookupField value={row.playerId} onChange={(playerId) => patch(index, { playerId })} /> : null}
            {row.method === "RoomCharge" ? (
              <TextField label={t("fb.tab.roomReference")} value={row.roomReference} onChange={(e) => patch(index, { roomReference: e.target.value })} required />
            ) : null}
          </div>
          {rows.length > 1 ? (
            <Button size="small" onClick={() => setRows((r) => r.filter((_, i) => i !== index))}>{t("common.removeLine")}</Button>
          ) : null}
        </fieldset>
      ))}
      <div className="span-all">
        <Button size="small" icon="add" onClick={() => setRows((r) => [...r, blank("Cash")])}>{t("fb.tab.addPayment")}</Button>
      </div>
    </OperationForm>
  );
}

type Active =
  | { readonly mode: "addLine" | "place" | "close" }
  | { readonly mode: "void"; readonly line: TabLine }
  | { readonly mode: "decide"; readonly request: VoidRequest }
  | null;

function TabDetailContent({ tabId }: { tabId: string }) {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const query = useTab(tabId);
  const [active, setActive] = useState<Active>(null);
  const tab = query.data;
  const close = () => setActive(null);
  const done = () => {
    close();
    query.reload();
  };
  const isOpen = tab?.status === "Open";
  const pendingVoidLines = new Set((tab?.voidRequests ?? []).filter((v) => v.status === "Pending").map((v) => v.lineId));
  const voidedLines = new Set((tab?.lines ?? []).filter((l) => l.reversesLineId).map((l) => l.reversesLineId));
  const lineName = (id: string) => tab?.lines.find((l) => l.id === id)?.name ?? id.slice(0, 8);
  const title = active?.mode === "addLine" ? t("fb.tab.addLine") : active?.mode === "place" ? t("fb.tab.assignPlace") : active?.mode === "close" ? t("fb.tab.close") : active?.mode === "void" ? t("fb.tab.requestVoid") : t("common.decision");

  return (
    <Page
      title={tab ? t("fb.tab.title", { place: tab.place }) : t("fb.tabs.title")}
      meta={tab ? <><StatusBadge status={tab.status} /> {formatDateTime(locale, tab.openedAt)}</> : null}
      actions={
        <>
          <Link className="btn" href={routes.fbTabs}>{t("common.back")}</Link>
          {isOpen && policy.can(SCREEN_TABS, "add_line") ? <Button icon="add" onClick={() => setActive({ mode: "addLine" })}>{t("fb.tab.addLine")}</Button> : null}
          {isOpen && policy.can(SCREEN_TABS, "assign") ? <Button onClick={() => setActive({ mode: "place" })}>{t("fb.tab.assignPlace")}</Button> : null}
          {isOpen && policy.can(SCREEN_TABS, "close") ? <Button variant="primary" onClick={() => setActive({ mode: "close" })}>{t("fb.tab.close")}</Button> : null}
          <Button icon="refresh" onClick={query.reload}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={query.error} />
      {tab ? (
        <div className="figures">
          <div className="figure"><span>{t("common.total")}</span><strong><Amount value={tab.total} /> {tab.currency}</strong></div>
          <div className="figure"><span>{t("fb.tab.taxTotal")}</span><strong><Amount value={tab.taxTotal} /> {tab.currency}</strong></div>
        </div>
      ) : null}
      <Section title={t("fb.tab.lines")} flush>
        <DataGrid<TabLine>
          label={t("fb.tab.lines")}
          rows={tab?.lines}
          loading={query.loading}
          rowKey={(l) => l.id}
          columns={[
            { key: "name", header: t("fb.tab.item"), cell: (l) => (l.reversesLineId ? `${l.name} (${t("fb.tab.voided")})` : l.name) },
            { key: "qty", header: t("fb.tab.quantity"), align: "end", cell: (l) => l.quantity },
            { key: "unit", header: t("fb.tab.unitPrice"), align: "end", cell: (l) => <Amount value={l.unitPrice} /> },
            { key: "tax", header: t("fb.menu.tax"), align: "end", cell: (l) => `% ${l.taxRatePercent}` },
            { key: "total", header: t("common.total"), align: "end", cell: (l) => <Amount value={l.total} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (l) =>
                isOpen && policy.can(SCREEN_TABS, "void_request") && !l.reversesLineId && !voidedLines.has(l.id) && !pendingVoidLines.has(l.id) ? (
                  <Button size="small" onClick={() => setActive({ mode: "void", line: l })}>{t("fb.tab.requestVoid")}</Button>
                ) : pendingVoidLines.has(l.id) ? (
                  <span className="muted">{t("fb.tab.voidPending")}</span>
                ) : null,
            },
          ]}
        />
      </Section>
      <div className="columns">
        <Section title={t("fb.tab.voids")} flush>
          <DataGrid<VoidRequest>
            label={t("fb.tab.voids")}
            rows={tab?.voidRequests}
            loading={query.loading}
            rowKey={(v) => v.id}
            columns={[
              { key: "line", header: t("fb.tab.item"), cell: (v) => lineName(v.lineId) },
              { key: "note", header: t("common.note"), className: "wrap", cell: (v) => v.note },
              { key: "status", header: t("common.status"), cell: (v) => <StatusBadge status={v.status} /> },
              {
                key: "actions",
                header: <span className="visually-hidden">{t("common.operations")}</span>,
                className: "actions",
                cell: (v) =>
                  v.status === "Pending" && policy.can(SCREEN_TABS, "void_approve") ? (
                    <Button size="small" onClick={() => setActive({ mode: "decide", request: v })}>{t("common.decide")}</Button>
                  ) : null,
              },
            ]}
          />
        </Section>
        <Section title={t("fb.tab.payments")} flush>
          <DataGrid
            label={t("fb.tab.payments")}
            rows={tab?.payments}
            loading={query.loading}
            rowKey={(p) => p.id}
            columns={[
              { key: "method", header: t("fb.tab.method"), cell: (p) => t(`fb.method.${p.method as "Cash"}`) },
              { key: "amount", header: t("common.amount"), align: "end", cell: (p) => <Amount value={p.amount} /> },
              { key: "ref", header: t("fb.tab.reference"), cell: (p) => p.roomReference ?? (p.playerId ? <code>{p.playerId.slice(0, 8)}</code> : "—") },
            ]}
          />
        </Section>
      </div>
      <PaymentCorrectionSection tab={tab} onChanged={query.reload} />
      <OperationDialog open={active !== null} title={title} onClose={close}>
        {tab && active?.mode === "addLine" ? <AddLineForm tab={tab} onCancel={close} onDone={done} /> : null}
        {tab && active?.mode === "place" ? <PlaceForm tab={tab} onCancel={close} onDone={done} /> : null}
        {tab && active?.mode === "close" ? <CloseForm tab={tab} onCancel={close} onDone={done} /> : null}
        {tab && active?.mode === "void" ? <VoidForm tab={tab} line={active.line} onCancel={close} onDone={done} /> : null}
        {tab && active?.mode === "decide" ? (
          <DecisionForm onCancel={close} onDone={done} decide={(approve, reasonCode) => (api) => createFbService(api).decideVoid(tab.id, active.request.id, approve, reasonCode)}>
            <p className="span-all">{lineName(active.request.lineId)}: {active.request.note}</p>
          </DecisionForm>
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function TabDetailPage({ tabId }: { tabId: string }) {
  return (
    <ScreenGuard screen={SCREEN_TABS}>
      <TabDetailContent tabId={tabId} />
    </ScreenGuard>
  );
}
