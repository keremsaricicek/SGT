"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { CURRENCIES, parsePositiveAmount } from "@/shared/format/decimal";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createFbService } from "../api/fbService";
import type { MenuItem } from "../api/types";
import { useMenu } from "../hooks/useFb";
import { SCREEN_MENU } from "./screens";

/** KDV oranı: 0 dahil, 0–100 arası; boş geçersizdir. */
export function parseTaxRate(value: string): string | null {
  const normalized = value.trim().replace(",", ".");
  if (!/^\d+(\.\d+)?$/.test(normalized)) return null;
  return Number(normalized) <= 100 ? normalized : null;
}

function DefineItemForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [name, setName] = useState("");
  const [category, setCategory] = useState("");
  const [currency, setCurrency] = useState("TRY");
  const [price, setPrice] = useState("");
  const [tax, setTax] = useState("10");
  const itemId = useRequestId(JSON.stringify([name, category, currency, price, tax]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const amount = parsePositiveAmount(price);
        const rate = parseTaxRate(tax);
        if (!name.trim() || !category.trim() || !amount || rate === null) return null;
        return (api) =>
          createFbService(api).defineMenuItem({ itemId, name: name.trim(), category: category.trim(), currency, price: amount, taxRatePercent: rate, reasonCode });
      }}
    >
      <TextField label={t("common.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <TextField label={t("fb.menu.category")} value={category} onChange={(e) => setCategory(e.target.value)} required />
      <SelectField label={t("common.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)} required>
        {CURRENCIES.map((c) => (
          <option key={c}>{c}</option>
        ))}
      </SelectField>
      <TextField label={t("fb.menu.price")} inputMode="decimal" autoComplete="off" value={price} onChange={(e) => setPrice(e.target.value)} required />
      <TextField label={t("fb.menu.tax")} inputMode="decimal" autoComplete="off" value={tax} onChange={(e) => setTax(e.target.value)} required />
    </OperationForm>
  );
}

function PriceForm({ item, onCancel, onDone }: { item: MenuItem; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [currency, setCurrency] = useState(item.currency);
  const [price, setPrice] = useState(String(item.price));
  const [tax, setTax] = useState(String(item.taxRatePercent));
  return (
    <OperationForm
      submitLabel={t("fb.menu.changePrice")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const amount = parsePositiveAmount(price);
        const rate = parseTaxRate(tax);
        if (!amount || rate === null) return null;
        return (api) => createFbService(api).changePrice(item.id, { currency, price: amount, taxRatePercent: rate, reasonCode });
      }}
    >
      <p className="span-all">{item.name}</p>
      <SelectField label={t("common.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)} required>
        {CURRENCIES.map((c) => (
          <option key={c}>{c}</option>
        ))}
      </SelectField>
      <TextField label={t("fb.menu.price")} inputMode="decimal" autoComplete="off" value={price} onChange={(e) => setPrice(e.target.value)} required />
      <TextField label={t("fb.menu.tax")} inputMode="decimal" autoComplete="off" value={tax} onChange={(e) => setTax(e.target.value)} required />
    </OperationForm>
  );
}

function ActiveForm({ item, onCancel, onDone }: { item: MenuItem; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const next = !item.isActive;
  return (
    <OperationForm
      submitLabel={next ? t("fb.menu.activate") : t("fb.menu.deactivate")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (api) => createFbService(api).setActive(item.id, next, reasonCode)}
    >
      <p className="span-all">{item.name}</p>
    </OperationForm>
  );
}

type Active = { readonly mode: "define" } | { readonly mode: "price" | "active"; readonly item: MenuItem } | null;

function MenuContent() {
  const { t } = useI18n();
  const { policy } = useAccess();
  const [activeOnly, setActiveOnly] = useState(false);
  const menu = useMenu(activeOnly);
  const [active, setActive] = useState<Active>(null);
  const close = () => setActive(null);
  const done = () => {
    close();
    menu.reload();
  };
  const canDefine = policy.can(SCREEN_MENU, "define");
  const title = active?.mode === "define" ? t("fb.menu.new") : active?.mode === "price" ? t("fb.menu.changePrice") : t("fb.menu.status");
  return (
    <Page
      title={t("fb.menu.title")}
      meta={menu.data ? t("common.records", { count: menu.data.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_MENU} action="define">
            <Button icon="add" onClick={() => setActive({ mode: "define" })}>{t("fb.menu.new")}</Button>
          </Can>
          <Button icon="refresh" onClick={menu.reload}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={menu.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={activeOnly ? "active" : ""} onChange={(e) => setActiveOnly(e.target.value === "active")}>
            <option value="">{t("common.all")}</option>
            <option value="active">{t("fb.menu.onlyActive")}</option>
          </SelectField>
        </div>
        <DataGrid<MenuItem>
          label={t("fb.menu.title")}
          rows={menu.data}
          loading={menu.loading}
          rowKey={(i) => i.id}
          rowClassName={(i) => (i.isActive ? undefined : "inactive")}
          columns={[
            { key: "name", header: t("common.name"), cell: (i) => i.name },
            { key: "category", header: t("fb.menu.category"), cell: (i) => i.category },
            { key: "price", header: t("fb.menu.price"), align: "end", cell: (i) => <><span className="muted">{i.currency}</span> <Amount value={i.price} /></> },
            { key: "tax", header: t("fb.menu.tax"), align: "end", cell: (i) => `% ${i.taxRatePercent}` },
            { key: "status", header: t("common.status"), cell: (i) => <Badge tone={i.isActive ? "success" : "neutral"}>{i.isActive ? t("common.active") : t("common.inactive")}</Badge> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (i) =>
                canDefine ? (
                  <>
                    <Button size="small" onClick={() => setActive({ mode: "price", item: i })}>{t("fb.menu.changePrice")}</Button>
                    <Button size="small" onClick={() => setActive({ mode: "active", item: i })}>{i.isActive ? t("fb.menu.deactivate") : t("fb.menu.activate")}</Button>
                  </>
                ) : null,
            },
          ]}
        />
      </Section>
      <OperationDialog open={active !== null} title={title} onClose={close}>
        {active?.mode === "define" ? <DefineItemForm onCancel={close} onDone={done} /> : null}
        {active?.mode === "price" ? <PriceForm item={active.item} onCancel={close} onDone={done} /> : null}
        {active?.mode === "active" ? <ActiveForm item={active.item} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function MenuPage() {
  return (
    <ScreenGuard screen={SCREEN_MENU}>
      <MenuContent />
    </ScreenGuard>
  );
}
