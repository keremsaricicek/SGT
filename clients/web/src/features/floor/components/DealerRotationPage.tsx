"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n, useT } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createDealerService } from "../api/dealerService";
import type { AssignDealerInput, DealerAssignment, DealerLookupItem } from "../api/dealerService";
import { useFloorTables } from "../hooks/useFloor";

const SCREEN = "live.dealer_rotation";

/** Dealer seçimi: İK aramasıyla bulunur; seçenekte yalnız ad ve personel kodu görünür. */
function DealerPicker({ value, onChange }: { value: DealerLookupItem | null; onChange: (dealer: DealerLookupItem | null) => void }) {
  const t = useT();
  const [term, setTerm] = useState("");
  const q = term.trim();
  const lookup = useApiQuery(q.length >= 2 ? `hr/employees/lookup?${q}` : null, (api) => createDealerService(api).lookupDealers(q));
  const options = [...(lookup.data ?? []), ...(value && !(lookup.data ?? []).some((d) => d.id === value.id) ? [value] : [])];
  const label = (d: DealerLookupItem) => `${d.firstName} ${d.lastName} (${d.number})`;
  return (
    <>
      <TextField label={t("dealer.search")} value={term} onChange={(e) => setTerm(e.target.value)} placeholder={t("dealer.searchHint")} />
      <SelectField
        label={t("dealer.dealer")}
        value={value?.id ?? ""}
        onChange={(e) => onChange(options.find((d) => d.id === e.target.value) ?? null)}
        required
      >
        <option value="">{t("dealer.choose")}</option>
        {options.map((d) => (
          <option key={d.id} value={d.id}>
            {label(d)}
          </option>
        ))}
      </SelectField>
    </>
  );
}

function AssignForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const tables = useFloorTables();
  const [tableId, setTableId] = useState("");
  const [dealer, setDealer] = useState<DealerLookupItem | null>(null);
  const assignmentId = useRequestId(`${tableId}:${dealer?.id ?? ""}`);
  return (
    <OperationForm
      submitLabel={t("dealer.assign")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        if (!tableId || !dealer) return null;
        const body: AssignDealerInput = { assignmentId, tableId, dealerId: dealer.id, dealerCode: dealer.number, reasonCode };
        return (api) => createDealerService(api).assign(body);
      }}
    >
      <SelectField label={t("dealer.table")} value={tableId} onChange={(e) => setTableId(e.target.value)} required>
        <option value="">{t("dealer.choose")}</option>
        {(tables.data ?? []).map((tb) => (
          <option key={tb.tableId} value={tb.tableId}>
            {tb.code}
          </option>
        ))}
      </SelectField>
      <DealerPicker value={dealer} onChange={setDealer} />
    </OperationForm>
  );
}

function DealerContent() {
  const t = useT();
  const { locale } = useI18n();
  const { policy: access } = useAccess();
  const [openOnly, setOpenOnly] = useState(true);
  const [token, setToken] = useState(0);
  const [assigning, setAssigning] = useState(false);
  const [ending, setEnding] = useState<DealerAssignment | null>(null);
  const list = useApiQuery(`floor/dealer-assignments?${openOnly}#${token}`, (api) => createDealerService(api).assignments(openOnly));
  const done = () => {
    setAssigning(false);
    setEnding(null);
    setToken((n) => n + 1);
  };

  return (
    <Page
      title={t("dealer.title")}
      meta={list.data ? t("common.records", { count: list.data.length }) : null}
      actions={
        <>
          <Can screen={SCREEN} action="assign">
            <Button icon="add" onClick={() => setAssigning(true)}>{t("dealer.assign")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error} />
      <Section title={t("dealer.assignments")} flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={openOnly ? "open" : "all"} onChange={(e) => setOpenOnly(e.target.value === "open")}>
            <option value="open">{t("dealer.openOnly")}</option>
            <option value="all">{t("common.all")}</option>
          </SelectField>
        </div>
        <DataGrid<DealerAssignment>
          label={t("dealer.assignments")}
          rows={list.data}
          loading={list.loading}
          rowKey={(a) => a.assignmentId}
          columns={[
            { key: "table", header: t("dealer.table"), cell: (a) => <code>{a.tableCode}</code> },
            { key: "dealer", header: t("dealer.code"), cell: (a) => <code>{a.dealerCode}</code> },
            { key: "start", header: t("dealer.startedAt"), cell: (a) => formatDateTime(locale, a.startedAt) },
            { key: "end", header: t("dealer.endedAt"), cell: (a) => formatDateTime(locale, a.endedAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("dealer.end")}</span>,
              className: "actions",
              cell: (a) =>
                a.endedAt == null && access.can(SCREEN, "end") ? (
                  <Button size="small" onClick={() => setEnding(a)}>{t("dealer.end")}</Button>
                ) : null,
            },
          ]}
        />
      </Section>
      <OperationDialog open={assigning} title={t("dealer.assign")} onClose={() => setAssigning(false)}>
        {assigning ? <AssignForm onCancel={() => setAssigning(false)} onDone={done} /> : null}
      </OperationDialog>
      <OperationDialog open={ending !== null} title={t("dealer.end")} onClose={() => setEnding(null)}>
        {ending ? (
          <OperationForm
            submitLabel={t("dealer.end")}
            onCancel={() => setEnding(null)}
            onDone={done}
            build={(reasonCode) => (api) => createDealerService(api).end(ending.assignmentId, reasonCode)}
          >
            <p className="span-all">
              {ending.tableCode} · <code>{ending.dealerCode}</code>
            </p>
          </OperationForm>
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function DealerRotationPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <DealerContent />
    </ScreenGuard>
  );
}
