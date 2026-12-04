"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createFbService } from "../api/fbService";
import type { StockItem, StockMovement } from "../api/types";
import { useMovements, useStockItems } from "../hooks/useFb";
import { SCREEN_STOCK } from "./screens";

interface FormProps {
  readonly onCancel: () => void;
  readonly onDone: () => void;
}

/** Stok miktarı: pozitif ondalık; sayımda sıfır da geçerlidir (sayılan miktar). */
export function parseQuantity(value: string, allowZero = false): string | null {
  const normalized = value.trim().replace(",", ".");
  if (!/^\d+(\.\d+)?$/.test(normalized)) return null;
  return allowZero || Number(normalized) > 0 ? normalized : null;
}

function DefineItemForm({ onCancel, onDone }: FormProps) {
  const { t } = useI18n();
  const [name, setName] = useState("");
  const [unit, setUnit] = useState("");
  const itemId = useRequestId(JSON.stringify([name, unit]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (name.trim() && unit.trim() ? (api) => createFbService(api).defineStockItem({ itemId, name: name.trim(), unit: unit.trim(), reasonCode }) : null)}
    >
      <TextField label={t("common.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <TextField label={t("fb.stock.unit")} value={unit} onChange={(e) => setUnit(e.target.value)} required placeholder={t("fb.stock.unitHint")} />
    </OperationForm>
  );
}

type Op = "receive" | "count" | "waste";

function MovementForm({ op, item, onCancel, onDone }: FormProps & { op: Op; item: StockItem }) {
  const { t } = useI18n();
  const [quantity, setQuantity] = useState("");
  const [note, setNote] = useState("");
  const movementId = useRequestId(JSON.stringify([op, item.id, quantity, note]));
  const label = op === "count" ? t("fb.stock.counted") : t("fb.stock.quantity");
  return (
    <OperationForm
      submitLabel={t(`fb.stock.${op}`)}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const amount = parseQuantity(quantity, op === "count");
        if (!amount) return null;
        if (op === "waste" && !note.trim()) return null;
        return (api) => {
          const svc = createFbService(api);
          if (op === "receive") return svc.receive({ movementId, stockItemId: item.id, quantity: amount, note: note.trim() || null, reasonCode });
          if (op === "count") return svc.count({ movementId, stockItemId: item.id, counted: amount, reasonCode });
          return svc.waste({ movementId, stockItemId: item.id, quantity: amount, note: note.trim(), reasonCode });
        };
      }}
    >
      <p className="span-all">
        {item.name} · {t("fb.stock.balance")}: <Amount value={item.balance} /> {item.unit}
      </p>
      <TextField label={`${label} (${item.unit})`} inputMode="decimal" autoComplete="off" value={quantity} onChange={(e) => setQuantity(e.target.value)} required />
      {op !== "count" ? <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} required={op === "waste"} /> : null}
    </OperationForm>
  );
}

function MovementsGrid({ item }: { item: StockItem }) {
  const { t, locale } = useI18n();
  const list = useMovements(item.id);
  return (
    <>
      <ProblemAlert error={list.error} />
      <DataGrid<StockMovement>
        label={t("fb.stock.movements")}
        rows={list.items}
        loading={list.loading}
        rowKey={(m) => m.id}
        density="compact"
        columns={[
          { key: "at", header: t("common.time"), cell: (m) => formatDateTime(locale, m.at) },
          { key: "kind", header: t("common.kind"), cell: (m) => (m.kind in KIND_KEYS ? t(KIND_KEYS[m.kind as keyof typeof KIND_KEYS]) : m.kind) },
          { key: "qty", header: t("fb.stock.quantity"), align: "end", cell: (m) => <Amount value={m.quantity} signed /> },
          { key: "note", header: t("common.note"), className: "wrap", cell: (m) => m.note },
        ]}
      />
      <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
    </>
  );
}

const KIND_KEYS = {
  Receipt: "fb.stock.kind.Receipt",
  Sale: "fb.stock.kind.Sale",
  CountAdjustment: "fb.stock.kind.CountAdjustment",
  Waste: "fb.stock.kind.Waste",
} as const;

type Active = { readonly mode: "define" } | { readonly mode: Op | "movements"; readonly item: StockItem } | null;

function StockContent() {
  const { t } = useI18n();
  const { policy } = useAccess();
  const items = useStockItems();
  const [active, setActive] = useState<Active>(null);
  const close = () => setActive(null);
  const done = () => {
    close();
    items.reload();
  };
  const title = !active ? "" : active.mode === "define" ? t("fb.stock.new") : active.mode === "movements" ? `${t("fb.stock.movements")}: ${active.item.name}` : t(`fb.stock.${active.mode}`);
  return (
    <Page
      title={t("fb.stock.title")}
      meta={items.data ? t("common.records", { count: items.data.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_STOCK} action="receive">
            <Button icon="add" onClick={() => setActive({ mode: "define" })}>{t("fb.stock.new")}</Button>
          </Can>
          <Button icon="refresh" onClick={items.reload}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={items.error} />
      <Section flush>
        <DataGrid<StockItem>
          label={t("fb.stock.title")}
          rows={items.data}
          loading={items.loading}
          rowKey={(i) => i.id}
          columns={[
            { key: "name", header: t("common.name"), cell: (i) => i.name },
            { key: "unit", header: t("fb.stock.unit"), cell: (i) => i.unit },
            { key: "balance", header: t("fb.stock.balance"), align: "end", cell: (i) => <Amount value={i.balance} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (i) => (
                <>
                  {policy.can(SCREEN_STOCK, "receive") ? <Button size="small" onClick={() => setActive({ mode: "receive", item: i })}>{t("fb.stock.receive")}</Button> : null}
                  {policy.can(SCREEN_STOCK, "count") ? <Button size="small" onClick={() => setActive({ mode: "count", item: i })}>{t("fb.stock.count")}</Button> : null}
                  {policy.can(SCREEN_STOCK, "waste") ? <Button size="small" onClick={() => setActive({ mode: "waste", item: i })}>{t("fb.stock.waste")}</Button> : null}
                  <Button size="small" onClick={() => setActive({ mode: "movements", item: i })}>{t("fb.stock.movements")}</Button>
                </>
              ),
            },
          ]}
        />
      </Section>
      <OperationDialog open={active !== null} title={title} onClose={close}>
        {active?.mode === "define" ? <DefineItemForm onCancel={close} onDone={done} /> : null}
        {active && active.mode !== "define" && active.mode !== "movements" ? <MovementForm op={active.mode} item={active.item} onCancel={close} onDone={done} /> : null}
        {active?.mode === "movements" ? <MovementsGrid item={active.item} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function StockPage() {
  return (
    <ScreenGuard screen={SCREEN_STOCK}>
      <StockContent />
    </ScreenGuard>
  );
}
