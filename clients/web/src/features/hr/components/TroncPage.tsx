"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHrService } from "../api/hrService";
import type { TroncShareView, TroncView } from "../api/hrService";
import { useTronc, useTroncPool, useEmployeeNames } from "../hooks/useHr";
import { HR_STATUSES } from "./LeavesPage";
import { SCREEN_TRONC } from "./screens";
import { EmployeePicker } from "./EmployeePicker";

interface ParticipantRow {
  readonly key: number;
  readonly employeeId: string;
  readonly weight: string;
}

const CURRENCIES = ["TRY", "EUR", "GBP", "USD"] as const;

/** Katılımcı satırları: her satır ayrı bir personel ve ağırlıktır; dağıtım sunucuda tutara oranlanır. */
function ParticipantsEditor({ rows, onChange }: { rows: ParticipantRow[]; onChange: (rows: ParticipantRow[]) => void }) {
  const { t } = useI18n();
  const update = (key: number, patch: Partial<ParticipantRow>) => onChange(rows.map((r) => (r.key === key ? { ...r, ...patch } : r)));
  return (
    <>
      {rows.map((r) => (
        <div key={r.key} className="grid-filter">
          <EmployeePicker value={r.employeeId} onChange={(id) => update(r.key, { employeeId: id })} required />
          <TextField label={t("hr.tronc.weight")} type="number" min={0} step="any" value={r.weight} onChange={(e) => update(r.key, { weight: e.target.value })} required />
          <Button size="small" variant="ghost" onClick={() => onChange(rows.filter((x) => x.key !== r.key))}>{t("hr.tronc.participant.remove")}</Button>
        </div>
      ))}
      <Button size="small" icon="add" onClick={() => onChange([...rows, { key: Date.now() + rows.length, employeeId: "", weight: "1" }])}>
        {t("hr.tronc.participant.add")}
      </Button>
    </>
  );
}

function CreateTroncForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [businessDate, setBusinessDate] = useState("");
  const [currency, setCurrency] = useState<string>(CURRENCIES[0]);
  const [total, setTotal] = useState("");
  const [rows, setRows] = useState<ParticipantRow[]>([{ key: 0, employeeId: "", weight: "1" }]);
  const requestId = useRequestId(JSON.stringify([businessDate, currency, total, rows.map((r) => [r.employeeId, r.weight])]));
  return (
    <OperationForm
      submitLabel={t("hr.tronc.create")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const amount = Number(total);
        const valid =
          businessDate &&
          amount > 0 &&
          rows.length > 0 &&
          rows.every((r) => r.employeeId.trim() && Number(r.weight) > 0);
        if (!valid) return null;
        const participants = rows.map((r) => ({ employeeId: r.employeeId.trim(), weight: String(Number(r.weight)) }));
        return (api) => createHrService(api).createTronc({ requestId, businessDate, currency, total: String(amount), participants, reasonCode });
      }}
    >
      <TextField label={t("hr.tronc.businessDate")} type="date" value={businessDate} onChange={(e) => setBusinessDate(e.target.value)} required />
      <SelectField label={t("common.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)} required>
        {CURRENCIES.map((c) => (
          <option key={c} value={c}>{c}</option>
        ))}
      </SelectField>
      <TextField label={t("common.amount")} type="number" min={0} step="any" value={total} onChange={(e) => setTotal(e.target.value)} required />
      <ParticipantsEditor rows={rows} onChange={setRows} />
    </OperationForm>
  );
}

function SharesSection({ poolId, token }: { poolId: string; token: number }) {
  const { t } = useI18n();
  const nameOf = useEmployeeNames();
  const pool = useTroncPool(poolId, token);
  const view: TroncView | undefined = pool.data;
  return (
    <Section title={t("hr.tronc.shares")} flush>
      <ProblemAlert error={pool.error} />
      {view ? (
        <DataGrid<TroncShareView>
          label={t("hr.tronc.shares")}
          rows={view.shares}
          rowKey={(x) => x.employeeId}
          columns={[
            { key: "emp", header: t("hr.employee.pick"), cell: (x) => nameOf(x.employeeId) },
            { key: "weight", header: t("hr.tronc.weight"), align: "end", cell: (x) => String(x.weight) },
            { key: "amount", header: t("common.amount"), align: "end", cell: (x) => `${view.currency} ${x.amount}` },
          ]}
        />
      ) : null}
    </Section>
  );
}

function TroncContent() {
  const { t, locale } = useI18n();
  const [status, setStatus] = useState("Pending");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const [selected, setSelected] = useState<string | null>(null);
  const list = useTronc(status, token);
  const reload = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("screen.hr.tronc")}
      actions={
        <Can screen={SCREEN_TRONC} action="create">
          <Button size="small" icon="add" onClick={() => setOpen(true)}>{t("hr.tronc.create")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {HR_STATUSES.map((s) => (
              <option key={s} value={s}>{t(`status.${s}`)}</option>
            ))}
          </SelectField>
        </div>
        <DataGrid<TroncView>
          label={t("screen.hr.tronc")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "date", header: t("hr.tronc.businessDate"), cell: (x) => formatDate(locale, x.businessDate) },
            { key: "total", header: t("common.amount"), align: "end", cell: (x) => `${x.currency} ${x.total}` },
            { key: "people", header: t("hr.tronc.participants"), align: "end", cell: (x) => String(x.shares.length) },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => (
                <span className="row-actions">
                  <Button size="small" variant="ghost" onClick={() => setSelected(x.id)}>{t("hr.tronc.showShares")}</Button>
                  {x.status === "Pending" ? (
                    <Can screen={SCREEN_TRONC} action="approve">
                      <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createHrService(api).decideTronc(x.id, true, rc)} onDone={reload} />
                      <ActionButton label={t("common.reject")} call={(rc) => (api) => createHrService(api).decideTronc(x.id, false, rc)} onDone={reload} />
                    </Can>
                  ) : null}
                </span>
              ),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      {selected ? <SharesSection poolId={selected} token={token} /> : null}
      <OperationDialog open={open} title={t("hr.tronc.create")} onClose={() => setOpen(false)}>
        <CreateTroncForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function TroncPage() {
  return (
    <ScreenGuard screen={SCREEN_TRONC}>
      <TroncContent />
    </ScreenGuard>
  );
}
