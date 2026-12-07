"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { CURRENCIES, parsePositiveAmount } from "@/shared/format/decimal";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createHotelService } from "../api/hotelService";
import type { CityLedgerAccountView, CityLedgerEntryView } from "../api/hotelService";
import { useCityLedgerAccount, useCityLedgerAccounts, useFolio } from "../hooks/useHotel";
import { ReservationField } from "./HotelPickers";
import { SCREEN_CITY_LEDGER } from "./screens";

export const CITY_LEDGER_METHODS = ["Cash", "Card", "BankTransfer"] as const;

function AccountForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [currency, setCurrency] = useState<string>("TRY");
  const accountId = useRequestId(JSON.stringify([code, name, currency]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        code.trim() && name.trim()
          ? (api) => createHotelService(api).defineCityLedgerAccount({ accountId, code: code.trim(), name: name.trim(), currency, reasonCode })
          : null
      }
    >
      <TextField label={t("hotel.cityLedger.code")} value={code} onChange={(e) => setCode(e.target.value)} required />
      <TextField label={t("common.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <SelectField label={t("common.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)} required>
        {CURRENCIES.map((c) => (
          <option key={c}>{c}</option>
        ))}
      </SelectField>
    </OperationForm>
  );
}

/** Bakiye bilgisi yalnız rezervasyon seçildikten sonra okunur (folyo kimliği rezervasyondur). */
function FolioBalanceHint({ reservationId }: { reservationId: string }) {
  const { t } = useI18n();
  const folio = useFolio(reservationId);
  return (
    <>
      <ProblemAlert error={folio.error} />
      {folio.data ? (
        <p className="span-all muted">
          {t("hotel.folio.balance")}: <Amount value={folio.data.balance} /> {folio.data.currency}
        </p>
      ) : null}
    </>
  );
}

/** Folyo bakiyesini cari hesaba aktarır: seçilen rezervasyonun folyo bakiyesi tek işlemle cariye geçer. */
function TransferForm({ account, onCancel, onDone }: { account: CityLedgerAccountView; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [reservationId, setReservationId] = useState("");
  const entryId = useRequestId(JSON.stringify([account.id, reservationId]));
  return (
    <OperationForm
      submitLabel={t("hotel.cityLedger.transfer")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        reservationId
          ? (api) => createHotelService(api).transferToCityLedger(reservationId, { accountId: account.id, entryId, reasonCode })
          : null
      }
    >
      <ReservationField value={reservationId} onChange={setReservationId} />
      {reservationId ? <FolioBalanceHint reservationId={reservationId} /> : null}
    </OperationForm>
  );
}

function SettleForm({ account, onCancel, onDone }: { account: CityLedgerAccountView; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [method, setMethod] = useState<string>(CITY_LEDGER_METHODS[0]);
  const [amount, setAmount] = useState("");
  const entryId = useRequestId(JSON.stringify([account.id, method, amount]));
  return (
    <OperationForm
      submitLabel={t("hotel.cityLedger.settle")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        return value ? (api) => createHotelService(api).settleCityLedger(account.id, { entryId, method, amount: value, reasonCode }) : null;
      }}
    >
      <SelectField label={t("hotel.folio.method")} value={method} onChange={(e) => setMethod(e.target.value)} required>
        {CITY_LEDGER_METHODS.map((m) => (
          <option key={m} value={m}>{label(t, `hotel.folio.method.${m}`)}</option>
        ))}
      </SelectField>
      <TextField label={`${t("common.amount")} (${account.currency})`} inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} required />
    </OperationForm>
  );
}

function AccountDetail({ accountId, onChanged }: { accountId: string; onChanged: () => void }) {
  const { t, locale } = useI18n();
  const detail = useCityLedgerAccount(accountId);
  const [dialog, setDialog] = useState<"transfer" | "settle" | null>(null);
  const data = detail.data;
  return (
    <Section
      title={data ? `${data.code} · ${data.name}` : t("hotel.cityLedger.account")}
      aside={data ? <span>{t("hotel.cityLedger.balance")}: <Amount value={data.balance} /> {data.currency}</span> : null}
      flush
    >
      <ProblemAlert error={detail.error} />
      <div className="toolbar-actions">
        <Can screen={SCREEN_CITY_LEDGER} action="transfer">
          <Button size="small" icon="undo" onClick={() => setDialog("transfer")}>{t("hotel.cityLedger.transfer")}</Button>
        </Can>
        <Can screen={SCREEN_CITY_LEDGER} action="settle">
          <Button size="small" icon="money" onClick={() => setDialog("settle")}>{t("hotel.cityLedger.settle")}</Button>
        </Can>
      </div>
      <DataGrid<CityLedgerEntryView>
        label={t("hotel.cityLedger.entries")}
        rows={data?.entries}
        loading={detail.loading}
        rowKey={(x) => x.id}
        density="compact"
        columns={[
          { key: "at", header: t("common.time"), cell: (x) => formatDateTime(locale, x.at) },
          { key: "kind", header: t("hotel.folio.kind"), cell: (x) => label(t, `hotel.cityLedger.kind.${x.kind}`) },
          { key: "dir", header: t("hotel.folio.direction"), cell: (x) => label(t, `hotel.folio.dir.${x.direction}`) },
          { key: "amount", header: t("common.amount"), align: "end", cell: (x) => <Amount value={x.direction === "Credit" ? `-${x.amount}` : x.amount} signed /> },
          { key: "method", header: t("hotel.folio.method"), cell: (x) => (x.method ? label(t, `hotel.folio.method.${x.method}`) : "—") },
        ]}
      />
      {data ? (
        <>
          <OperationDialog open={dialog === "transfer"} title={t("hotel.cityLedger.transfer")} onClose={() => setDialog(null)}>
            <TransferForm account={data} onCancel={() => setDialog(null)} onDone={() => { setDialog(null); detail.reload(); onChanged(); }} />
          </OperationDialog>
          <OperationDialog open={dialog === "settle"} title={t("hotel.cityLedger.settle")} onClose={() => setDialog(null)}>
            <SettleForm account={data} onCancel={() => setDialog(null)} onDone={() => { setDialog(null); detail.reload(); onChanged(); }} />
          </OperationDialog>
        </>
      ) : null}
    </Section>
  );
}

function CityLedgerContent() {
  const { t } = useI18n();
  const accounts = useCityLedgerAccounts();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [open, setOpen] = useState(false);

  return (
    <Page
      title={t("screen.hotel.city_ledger")}
      actions={
        <Can screen={SCREEN_CITY_LEDGER} action="define">
          <Button size="small" icon="add" onClick={() => setOpen(true)}>{t("hotel.cityLedger.define")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={accounts.error} />
      <Section flush>
        <DataGrid<CityLedgerAccountView>
          label={t("screen.hotel.city_ledger")}
          rows={accounts.data}
          loading={accounts.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "code", header: t("hotel.cityLedger.code"), cell: (x) => x.code },
            { key: "name", header: t("common.name"), cell: (x) => x.name },
            { key: "currency", header: t("common.currency"), cell: (x) => x.currency },
            { key: "balance", header: t("hotel.cityLedger.balance"), align: "end", cell: (x) => <Amount value={x.balance} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => <Button size="small" onClick={() => setSelectedId(x.id)}>{t("common.details")}</Button>,
            },
          ]}
        />
      </Section>
      {selectedId ? <AccountDetail accountId={selectedId} onChanged={() => accounts.reload()} /> : null}
      <OperationDialog open={open} title={t("hotel.cityLedger.define")} onClose={() => setOpen(false)}>
        <AccountForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); accounts.reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function CityLedgerPage() {
  return (
    <ScreenGuard screen={SCREEN_CITY_LEDGER}>
      <CityLedgerContent />
    </ScreenGuard>
  );
}
