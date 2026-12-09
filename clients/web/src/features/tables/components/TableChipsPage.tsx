"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { parsePositiveAmount } from "@/shared/format/decimal";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n, useT } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { AmountField } from "@/shared/ui/MoneyFields";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { MOVEMENT_INSTRUMENTS, createTableService } from "../api/tableService";
import type { TableStockLine } from "../api/tableService";
import { useMovements, useTableStock, useTables } from "../hooks/useTables";
import { SCREEN_CHIPS } from "./screens";
import { TableOperationsGrid } from "./TableOperationsGrid";
import { TableSelect } from "./TableSelect";

function MovementForm({ kind, onCancel, onDone }: { kind: "fills" | "credits"; onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const tables = useTables(0);
  const [code, setCode] = useState("");
  const [instrument, setInstrument] = useState<string>("Chips");
  const [amount, setAmount] = useState("");
  const [note, setNote] = useState("");
  const table = tables.data?.find((x) => x.code === code);
  const requestId = useRequestId(JSON.stringify([kind, code, instrument, amount, note]));
  return (
    <OperationForm
      submitLabel={t("vault.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        if (!table || !value || !note.trim()) return null;
        return (api) =>
          createTableService(api).requestMovement(kind, {
            requestId,
            tableCode: table.code,
            lines: [{ instrument: instrument as "Chips", currency: table.currency, amount: value }],
            note: note.trim(),
            reasonCode,
          });
      }}
    >
      <TableSelect tables={tables.data} value={code} onChange={setCode} onlyOpen />
      <SelectField label={t("money.instrument")} value={instrument} onChange={(e) => setInstrument(e.target.value)} required>
        {MOVEMENT_INSTRUMENTS.map((i) => (
          <option key={i} value={i}>
            {t(`instrument.${i}`)}
          </option>
        ))}
      </SelectField>
      <AmountField label={`${t("common.amount")}${table ? ` (${table.currency})` : ""}`} value={amount} onChange={setAmount} />
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} required className="span-all" />
      <p className="muted span-all">{t("tbl.noPersonalData")}</p>
    </OperationForm>
  );
}

function ChipsContent() {
  const { t } = useI18n();
  const [token, setToken] = useState(0);
  const [status, setStatus] = useState("");
  const stock = useTableStock(token);
  const list = useMovements(status, token);
  const [dialog, setDialog] = useState<"fills" | "credits" | null>(null);
  const refresh = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("tbl.chipsTitle")}
      actions={
        <>
          <Can screen={SCREEN_CHIPS} action="request">
            <Button icon="add" onClick={() => setDialog("fills")}>{t("kind.TableFill")}</Button>
            <Button icon="add" onClick={() => setDialog("credits")}>{t("kind.TableCredit")}</Button>
          </Can>
          <Button icon="refresh" onClick={refresh}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={stock.error} />
      <Section title={t("tbl.stock")} flush>
        <DataGrid<TableStockLine>
          label={t("tbl.stock")}
          rows={stock.data}
          loading={stock.loading}
          rowKey={(l) => `${l.tableCode}-${l.instrument}-${l.currency}`}
          columns={[
            { key: "table", header: t("tbl.table"), cell: (l) => <strong>{l.tableCode}</strong> },
            { key: "instrument", header: t("money.instrument"), cell: (l) => t(`instrument.${l.instrument as "Cash"}`) },
            { key: "currency", header: t("common.currency"), cell: (l) => l.currency },
            { key: "amount", header: t("common.amount"), align: "end", cell: (l) => <Amount value={l.amount} /> },
          ]}
        />
      </Section>
      <Section title={t("common.operations")} flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {["Pending", "Approved", "Rejected"].map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}` as "status.Pending")}
              </option>
            ))}
          </SelectField>
        </div>
        <TableOperationsGrid
          title={t("common.operations")}
          rows={list.items}
          loading={list.loading}
          error={list.error}
          hasMore={list.hasMore}
          loadingMore={list.loadingMore}
          onLoadMore={() => void list.loadMore()}
          decisionScreen={SCREEN_CHIPS}
          decide={(id, approve, reasonCode) => (api) => createTableService(api).decideMovement(id, approve, reasonCode)}
          onChanged={refresh}
        />
      </Section>
      <OperationDialog open={dialog !== null} title={dialog === "fills" ? t("kind.TableFill") : t("kind.TableCredit")} onClose={() => setDialog(null)}>
        {dialog ? (
          <MovementForm
            kind={dialog}
            onCancel={() => setDialog(null)}
            onDone={() => {
              setDialog(null);
              refresh();
            }}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function TableChipsPage() {
  return (
    <ScreenGuard screen={SCREEN_CHIPS}>
      <ChipsContent />
    </ScreenGuard>
  );
}
