"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { parsePositiveAmount } from "@/shared/format/decimal";
import { useI18n, useT } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { CurrencyField, AmountField } from "@/shared/ui/MoneyFields";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { GAME_TYPES, createTableService, parseNonNegative, parseOptionalNonNegative } from "../api/tableService";
import type { TableRow } from "../api/tableService";
import { useTables } from "../hooks/useTables";
import { SCREEN_SESSION, SCREEN_TABLES } from "./screens";

type Dialog = { kind: "define" } | { kind: "edit" | "active" | "open" | "close"; table: TableRow } | null;

interface LimitsState {
  code: string;
  gameType: string;
  currency: string;
  minBet: string;
  maxBet: string;
  houseEdge: string;
  handsPerHour: string;
}

function initial(table?: TableRow): LimitsState {
  return {
    code: table?.code ?? "",
    gameType: table?.gameType ?? "Blackjack",
    currency: table?.currency ?? "TRY",
    minBet: table ? String(table.minBet) : "",
    maxBet: table ? String(table.maxBet) : "",
    houseEdge: table ? String(table.houseEdgePercent) : "2",
    handsPerHour: table ? String(table.handsPerHour) : "60",
  };
}

function TableForm({ table, onCancel, onDone }: { table?: TableRow; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const [s, setS] = useState(initial(table));
  const set = (patch: Partial<LimitsState>) => setS((prev) => ({ ...prev, ...patch }));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const min = parsePositiveAmount(s.minBet);
        const max = parsePositiveAmount(s.maxBet);
        const edge = parseNonNegative(s.houseEdge);
        const hands = Number(s.handsPerHour);
        if (!min || !max || edge === null || !Number.isInteger(hands) || hands < 1 || (!table && s.code.trim().length < 2)) return null;
        const body = { gameType: s.gameType as (typeof GAME_TYPES)[number], minBet: min, maxBet: max, houseEdgePercent: edge, handsPerHour: hands, reasonCode };
        return (api) =>
          table
            ? createTableService(api).update(table.tableId, body)
            : createTableService(api).define({ ...body, code: s.code.trim(), currency: s.currency });
      }}
    >
      {table ? null : <TextField label={t("tbl.code")} value={s.code} onChange={(e) => set({ code: e.target.value })} maxLength={20} required />}
      <SelectField label={t("tbl.game")} value={s.gameType} onChange={(e) => set({ gameType: e.target.value })} required>
        {GAME_TYPES.map((g) => (
          <option key={g} value={g}>
            {g}
          </option>
        ))}
      </SelectField>
      {table ? <TextField label={t("common.currency")} value={s.currency} readOnly /> : <CurrencyField value={s.currency} onChange={(currency) => set({ currency })} />}
      <AmountField label={t("tbl.minBet")} value={s.minBet} onChange={(minBet) => set({ minBet })} />
      <AmountField label={t("tbl.maxBet")} value={s.maxBet} onChange={(maxBet) => set({ maxBet })} />
      <AmountField label={t("tbl.houseEdge")} value={s.houseEdge} onChange={(houseEdge) => set({ houseEdge })} />
      <TextField label={t("tbl.handsPerHour")} value={s.handsPerHour} onChange={(e) => set({ handsPerHour: e.target.value })} inputMode="numeric" required />
    </OperationForm>
  );
}

function ActiveForm({ table, onCancel, onDone }: { table: TableRow; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const activate = table.isActive === false;
  return (
    <OperationForm
      submitLabel={activate ? t("tbl.activate") : t("tbl.deactivate")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (api) => createTableService(api).setActive(table.tableId, activate, reasonCode)}
    >
      <p className="span-all">{activate ? t("tbl.activateHint", { code: table.code }) : t("tbl.deactivateHint", { code: table.code })}</p>
    </OperationForm>
  );
}

function OpenForm({ table, onCancel, onDone }: { table: TableRow; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const [stock, setStock] = useState("");
  return (
    <OperationForm
      submitLabel={t("tbl.open")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parseOptionalNonNegative(stock);
        return value === undefined ? null : (api) => createTableService(api).open(table.tableId, value, reasonCode);
      }}
    >
      <AmountField label={`${t("tbl.openingStock")} (${table.currency})`} value={stock} onChange={setStock} />
    </OperationForm>
  );
}

function CloseForm({ table, onCancel, onDone }: { table: TableRow; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const [stock, setStock] = useState("");
  return (
    <OperationForm
      submitLabel={t("tbl.close")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parseOptionalNonNegative(stock);
        return value === undefined ? null : (api) => createTableService(api).close(table.tableId, value, reasonCode);
      }}
    >
      <AmountField label={`${t("tbl.closingStock")} (${table.currency})`} value={stock} onChange={setStock} />
      <p className="muted span-all">{t("tbl.closingHint")}</p>
    </OperationForm>
  );
}

function TablesContent() {
  const { t } = useI18n();
  const [token, setToken] = useState(0);
  const tables = useTables(token);
  const [dialog, setDialog] = useState<Dialog>(null);
  const done = () => {
    setDialog(null);
    setToken((n) => n + 1);
  };
  const titleOf = (d: NonNullable<Dialog>) => (d.kind === "define" ? t("tbl.add") : `${t(`tbl.${d.kind}` as "tbl.open")} · ${d.table.code}`);
  return (
    <Page
      title={t("tbl.title")}
      actions={
        <>
          <Can screen={SCREEN_TABLES} action="define">
            <Button icon="add" onClick={() => setDialog({ kind: "define" })}>{t("tbl.add")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={tables.error} />
      <Section title={t("tbl.list")} aside={tables.data ? t("common.records", { count: tables.data.length }) : null} flush>
        <DataGrid<TableRow>
          label={t("tbl.list")}
          rows={tables.data}
          loading={tables.loading}
          rowKey={(x) => x.tableId}
          columns={[
            { key: "code", header: t("tbl.code"), cell: (x) => <strong>{x.code}</strong> },
            { key: "game", header: t("tbl.game"), cell: (x) => x.gameType },
            { key: "currency", header: t("common.currency"), cell: (x) => x.currency },
            { key: "min", header: t("tbl.minBet"), align: "end", cell: (x) => <Amount value={x.minBet} /> },
            { key: "max", header: t("tbl.maxBet"), align: "end", cell: (x) => <Amount value={x.maxBet} /> },
            { key: "edge", header: t("tbl.houseEdge"), align: "end", cell: (x) => `%${x.houseEdgePercent}` },
            { key: "hands", header: t("tbl.handsPerHour"), align: "end", cell: (x) => x.handsPerHour },
            {
              key: "state",
              header: t("common.status"),
              cell: (x) =>
                x.isActive === false ? <Badge tone="neutral">{t("tbl.inactive")}</Badge> : <Badge tone={x.isOpen ? "success" : "info"}>{x.isOpen ? t("tbl.isOpen") : t("tbl.isClosed")}</Badge>,
            },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => (
                <>
                  <Can screen={SCREEN_TABLES} action="edit">
                    <Button size="small" onClick={() => setDialog({ kind: "edit", table: x })}>{t("tbl.edit")}</Button>
                  </Can>
                  <Can screen={SCREEN_TABLES} action="deactivate">
                    {!x.isOpen ? <Button size="small" onClick={() => setDialog({ kind: "active", table: x })}>{x.isActive === false ? t("tbl.activate") : t("tbl.deactivate")}</Button> : null}
                  </Can>
                  {x.isActive !== false ? (
                    <Can screen={SCREEN_SESSION} action={x.isOpen ? "close" : "open"}>
                      <Button size="small" onClick={() => setDialog({ kind: x.isOpen ? "close" : "open", table: x })}>{x.isOpen ? t("tbl.close") : t("tbl.open")}</Button>
                    </Can>
                  ) : null}
                </>
              ),
            },
          ]}
        />
      </Section>
      <OperationDialog open={dialog !== null} title={dialog ? titleOf(dialog) : ""} onClose={() => setDialog(null)}>
        {dialog?.kind === "define" ? <TableForm onCancel={() => setDialog(null)} onDone={done} /> : null}
        {dialog?.kind === "edit" ? <TableForm table={dialog.table} onCancel={() => setDialog(null)} onDone={done} /> : null}
        {dialog?.kind === "active" ? <ActiveForm table={dialog.table} onCancel={() => setDialog(null)} onDone={done} /> : null}
        {dialog?.kind === "open" ? <OpenForm table={dialog.table} onCancel={() => setDialog(null)} onDone={done} /> : null}
        {dialog?.kind === "close" ? <CloseForm table={dialog.table} onCancel={() => setDialog(null)} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function TablesPage() {
  return (
    <ScreenGuard screen={SCREEN_TABLES}>
      <TablesContent />
    </ScreenGuard>
  );
}
