"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createFbService } from "../api/fbService";
import type { RecipeLine, StockItem } from "../api/types";
import { useMenu, useRecipe, useStockItems } from "../hooks/useFb";
import { SCREEN_RECIPES } from "./screens";
import { parseQuantity } from "./StockPage";

interface Row {
  readonly key: number;
  readonly stockItemId: string;
  readonly quantity: string;
}

/** Reçete satırları: her stok kalemi bir kez, miktar pozitif. Geçersizse null (boş reçete de geçerlidir: reçeteyi temizler). */
export function toRecipeLines(rows: readonly Row[]): RecipeLine[] | null {
  const seen = new Set<string>();
  const lines: RecipeLine[] = [];
  for (const row of rows) {
    const quantity = parseQuantity(row.quantity);
    if (!row.stockItemId || !quantity || seen.has(row.stockItemId)) return null;
    seen.add(row.stockItemId);
    lines.push({ stockItemId: row.stockItemId, quantity });
  }
  return lines;
}

function RecipeForm({ menuItemId, initial, stock, onCancel, onDone }: { menuItemId: string; initial: readonly RecipeLine[]; stock: readonly StockItem[]; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [rows, setRows] = useState<Row[]>(() => initial.map((l, key) => ({ key, stockItemId: l.stockItemId, quantity: String(l.quantity) })));
  const [next, setNext] = useState(initial.length);
  const patch = (key: number, change: Partial<Row>) => setRows((r) => r.map((row) => (row.key === key ? { ...row, ...change } : row)));
  return (
    <OperationForm
      submitLabel={t("fb.recipes.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const lines = toRecipeLines(rows);
        return lines ? (api) => createFbService(api).saveRecipe(menuItemId, lines, reasonCode) : null;
      }}
    >
      <p className="info-note span-all">{t("fb.recipes.hint")}</p>
      {rows.map((row, index) => (
        <fieldset key={row.key} className="subform span-all">
          <legend>{t("fb.recipes.ingredient")} {index + 1}</legend>
          <div className="form-grid">
            <SelectField label={t("fb.recipes.ingredient")} value={row.stockItemId} onChange={(e) => patch(row.key, { stockItemId: e.target.value })} required>
              <option value="">—</option>
              {stock.map((s) => (
                <option key={s.id} value={s.id}>
                  {s.name} ({s.unit})
                </option>
              ))}
            </SelectField>
            <TextField label={t("fb.stock.quantity")} inputMode="decimal" autoComplete="off" value={row.quantity} onChange={(e) => patch(row.key, { quantity: e.target.value })} required />
          </div>
          <Button size="small" onClick={() => setRows((r) => r.filter((x) => x.key !== row.key))}>{t("common.removeLine")}</Button>
        </fieldset>
      ))}
      <div className="span-all">
        <Button
          size="small"
          icon="add"
          onClick={() => {
            setRows((r) => [...r, { key: next, stockItemId: "", quantity: "" }]);
            setNext((n) => n + 1);
          }}
        >
          {t("common.addLine")}
        </Button>
      </div>
    </OperationForm>
  );
}

function RecipesContent() {
  const { t } = useI18n();
  const menu = useMenu(false);
  const stock = useStockItems();
  const [chosen, setChosen] = useState("");
  const menuItemId = chosen || menu.data?.[0]?.id || null;
  const recipe = useRecipe(menuItemId);
  const [open, setOpen] = useState(false);
  const stockName = (id: string) => stock.data?.find((s) => s.id === id);
  const lines = recipe.data?.lines;
  return (
    <Page
      title={t("fb.recipes.title")}
      actions={
        <>
          <Can screen={SCREEN_RECIPES} action="define">
            <Button icon="add" onClick={() => setOpen(true)} disabled={!menuItemId || recipe.loading}>{t("fb.recipes.edit")}</Button>
          </Can>
          <Button icon="refresh" onClick={recipe.reload}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={menu.error ?? stock.error ?? recipe.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("fb.tab.item")} value={menuItemId ?? ""} onChange={(e) => setChosen(e.target.value)}>
            {(menu.data ?? []).map((i) => (
              <option key={i.id} value={i.id}>
                {i.name}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<RecipeLine>
          label={t("fb.recipes.title")}
          rows={recipe.loading ? undefined : (lines ?? [])}
          loading={recipe.loading}
          rowKey={(l) => l.stockItemId}
          columns={[
            { key: "item", header: t("fb.recipes.ingredient"), cell: (l) => stockName(l.stockItemId)?.name ?? l.stockItemId.slice(0, 8) },
            { key: "qty", header: t("fb.stock.quantity"), align: "end", cell: (l) => <Amount value={l.quantity} /> },
            { key: "unit", header: t("fb.stock.unit"), cell: (l) => stockName(l.stockItemId)?.unit ?? "" },
          ]}
        />
      </Section>
      <OperationDialog open={open} title={t("fb.recipes.edit")} onClose={() => setOpen(false)}>
        {menuItemId ? (
          <RecipeForm
            menuItemId={menuItemId}
            initial={lines ?? []}
            stock={stock.data ?? []}
            onCancel={() => setOpen(false)}
            onDone={() => {
              setOpen(false);
              recipe.reload();
            }}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function RecipesPage() {
  return (
    <ScreenGuard screen={SCREEN_RECIPES}>
      <RecipesContent />
    </ScreenGuard>
  );
}
