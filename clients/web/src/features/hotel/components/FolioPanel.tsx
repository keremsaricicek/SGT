"use client";

import { useState } from "react";
import { Can } from "@/shared/access/AccessProvider";
import { PlayerLink } from "@/shared/cross/CrossLinks";
import { parsePositiveAmount } from "@/shared/format/decimal";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHotelService } from "../api/hotelService";
import type { FolioEntryView, FolioReversalView, FolioSummaryView, FolioView } from "../api/hotelService";
import type { Translate } from "@/shared/i18n/I18nProvider";
import { useFolio, useReservationFolios } from "../hooks/useHotel";
import { SCREEN_FOLIOS, SCREEN_PAYMENTS } from "./screens";

export const CHARGE_KINDS = ["RoomCharge", "FoodBeverage", "Spa", "MeetingRoom", "Laundry", "Other"] as const;
export const PAYMENT_METHODS = ["Cash", "Card", "BankTransfer", "Comp"] as const;
/** Bir rezervasyonda en fazla folyo sayısı (ana folyo dahil); sunucu kuralıyla aynı. */
export const MAX_FOLIOS_PER_RESERVATION = 4;

function SplitForm({ reservationId, onCancel, onDone }: { reservationId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [name, setName] = useState("");
  const folioId = useRequestId(JSON.stringify([reservationId, name]));
  return (
    <OperationForm
      submitLabel={t("hotel.folio.split")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        name.trim() ? (api) => createHotelService(api).openSplitFolio(reservationId, { folioId, label: name.trim(), reasonCode }) : null
      }
    >
      <TextField label={t("hotel.folio.splitLabel")} value={name} onChange={(e) => setName(e.target.value)} required />
    </OperationForm>
  );
}

/** Folyo adı: pencere numarası ve varsa etiket; kimlik gösterilmez. */
export function folioName(t: Translate, folio: FolioSummaryView): string {
  return folio.label ? `${t("hotel.folio.window", { n: folio.window })} · ${folio.label}` : t("hotel.folio.window", { n: folio.window });
}

function TransferForm({
  reservationId,
  entries,
  folios,
  onCancel,
  onDone,
}: {
  reservationId: string;
  entries: readonly FolioEntryView[];
  folios: readonly FolioSummaryView[];
  onCancel: () => void;
  onDone: () => void;
}) {
  const { t } = useI18n();
  const charges = entries.filter((e) => (CHARGE_KINDS as readonly string[]).includes(e.kind) && !e.reversesEntryId);
  const targets = folios.filter((f) => f.id !== reservationId);
  const [entryId, setEntryId] = useState(charges[0]?.id ?? "");
  const [toFolioId, setToFolioId] = useState(targets[0]?.id ?? "");
  const transferId = useRequestId(JSON.stringify([reservationId, entryId, toFolioId]));
  return (
    <OperationForm
      submitLabel={t("hotel.folio.transfer")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        entryId && toFolioId
          ? (api) => createHotelService(api).transferCharge(reservationId, { transferId, entryId, toFolioId, reasonCode })
          : null
      }
    >
      <SelectField label={t("hotel.folio.entry")} value={entryId} onChange={(e) => setEntryId(e.target.value)} required>
        {charges.map((e) => (
          <option key={e.id} value={e.id}>{label(t, `hotel.folio.kind.${e.kind}`)} · {e.amount} · {e.description}</option>
        ))}
      </SelectField>
      <SelectField label={t("hotel.folio.target")} value={toFolioId} onChange={(e) => setToFolioId(e.target.value)} required>
        {targets.map((f) => (
          <option key={f.id} value={f.id}>{folioName(t, f)}</option>
        ))}
      </SelectField>
    </OperationForm>
  );
}

function SplitFoliosGrid({ folios, reservationId }: { folios: readonly FolioSummaryView[]; reservationId: string }) {
  const { t } = useI18n();
  return (
    <DataGrid<FolioSummaryView>
      label={t("hotel.folio.folios")}
      rows={folios}
      rowKey={(x) => x.id}
      density="compact"
      columns={[
        { key: "name", header: t("hotel.folio.folioName"), cell: (x) => (x.id === reservationId ? t("hotel.folio.main") : folioName(t, x)) },
        { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
        { key: "balance", header: t("hotel.folio.balance"), align: "end", cell: (x) => <Amount value={x.balance} /> },
      ]}
    />
  );
}

function ChargeForm({ reservationId, onCancel, onDone }: { reservationId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [kind, setKind] = useState<string>(CHARGE_KINDS[0]);
  const [amount, setAmount] = useState("");
  const [description, setDescription] = useState("");
  const entryId = useRequestId(JSON.stringify([reservationId, kind, amount, description]));
  return (
    <OperationForm
      submitLabel={t("hotel.folio.addCharge")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        return value && description.trim()
          ? (api) => createHotelService(api).postCharge(reservationId, { entryId, kind, amount: value, description: description.trim(), reasonCode })
          : null;
      }}
    >
      <SelectField label={t("hotel.folio.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {CHARGE_KINDS.map((k) => (
          <option key={k} value={k}>{label(t, `hotel.folio.kind.${k}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("common.amount")} inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} required />
      <TextField label={t("common.note")} value={description} onChange={(e) => setDescription(e.target.value)} required />
    </OperationForm>
  );
}

function PaymentForm({ reservationId, currency, onCancel, onDone }: { reservationId: string; currency: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [method, setMethod] = useState<string>(PAYMENT_METHODS[0]);
  const [amount, setAmount] = useState("");
  const [isDeposit, setIsDeposit] = useState(false);
  const paymentId = useRequestId(JSON.stringify([reservationId, method, amount, isDeposit]));
  return (
    <OperationForm
      submitLabel={t("hotel.folio.takePayment")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = parsePositiveAmount(amount);
        return value
          ? (api) => createHotelService(api).takePayment(reservationId, { paymentId, method, amount: value, currency, isDeposit, reasonCode })
          : null;
      }}
    >
      <SelectField label={t("hotel.folio.method")} value={method} onChange={(e) => setMethod(e.target.value)} required>
        {PAYMENT_METHODS.map((m) => (
          <option key={m} value={m}>{label(t, `hotel.folio.method.${m}`)}</option>
        ))}
      </SelectField>
      <TextField label={`${t("common.amount")} (${currency})`} inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} required />
      <label className="field">
        <span>{t("hotel.folio.isDeposit")}</span>
        <input type="checkbox" checked={isDeposit} onChange={(e) => setIsDeposit(e.target.checked)} />
      </label>
    </OperationForm>
  );
}

function ReversalForm({ folio, onCancel, onDone }: { folio: FolioView; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const reversible = folio.entries.filter((e) => !e.reversesEntryId);
  const [entryId, setEntryId] = useState(reversible[0]?.id ?? "");
  const [note, setNote] = useState("");
  const requestId = useRequestId(JSON.stringify([folio.id, entryId, note]));
  return (
    <OperationForm
      submitLabel={t("hotel.folio.requestReversal")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        entryId && note.trim()
          ? (api) => createHotelService(api).requestReversal(folio.id, { requestId, entryId, note: note.trim(), reasonCode })
          : null
      }
    >
      <SelectField label={t("hotel.folio.entry")} value={entryId} onChange={(e) => setEntryId(e.target.value)} required>
        {reversible.map((e) => (
          <option key={e.id} value={e.id}>{label(t, `hotel.folio.kind.${e.kind}`)} · {e.amount} · {e.description}</option>
        ))}
      </SelectField>
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} required />
    </OperationForm>
  );
}

function EntriesGrid({ entries }: { entries: readonly FolioEntryView[] }) {
  const { t, locale } = useI18n();
  return (
    <DataGrid<FolioEntryView>
      label={t("hotel.folio.entries")}
      rows={entries}
      rowKey={(x) => x.id}
      density="compact"
      columns={[
        { key: "at", header: t("common.time"), cell: (x) => formatDateTime(locale, x.at) },
        { key: "kind", header: t("hotel.folio.kind"), cell: (x) => label(t, `hotel.folio.kind.${x.kind}`) },
        { key: "dir", header: t("hotel.folio.direction"), cell: (x) => label(t, `hotel.folio.dir.${x.direction}`) },
        { key: "amount", header: t("common.amount"), align: "end", cell: (x) => <Amount value={x.direction === "Credit" ? `-${x.amount}` : x.amount} signed /> },
        { key: "tax", header: t("hotel.folio.tax"), align: "end", cell: (x) => <Amount value={x.tax} /> },
        { key: "desc", header: t("common.note"), className: "wrap", cell: (x) => (x.playerId ? <>{x.description} <PlayerLink playerId={x.playerId} /></> : x.description) },
      ]}
    />
  );
}

function ReversalsGrid({ reversals, folioId, entries }: { reversals: readonly FolioReversalView[]; folioId: string; entries: readonly FolioEntryView[] }) {
  const { t } = useI18n();
  return (
    <DataGrid<FolioReversalView>
      label={t("hotel.folio.reversals")}
      rows={reversals}
      rowKey={(x) => x.id}
      density="compact"
      columns={[
        { key: "entry", header: t("hotel.folio.entry"), cell: (x) => entries.find((e) => e.id === x.entryId)?.description ?? "—" },
        { key: "note", header: t("common.note"), className: "wrap", cell: (x) => x.note },
        { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
        {
          key: "decide",
          header: <span className="visually-hidden">{t("common.operations")}</span>,
          className: "actions",
          cell: (x) =>
            x.status === "Pending" ? (
              <Can screen={SCREEN_FOLIOS} action="reverse_approve">
                <span className="row-actions">
                  <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createHotelService(api).decideReversal(folioId, x.id, true, rc)} />
                  <ActionButton label={t("common.reject")} call={(rc) => (api) => createHotelService(api).decideReversal(folioId, x.id, false, rc)} />
                </span>
              </Can>
            ) : null,
        },
      ]}
    />
  );
}

/** Folyo (hesap) paneli: kalem ekle, gece kaydı, tahsilat, dört gözlü iptal. FolioId = ReservationId. */
export function FolioPanel({ reservationId }: { reservationId: string }) {
  const { t } = useI18n();
  const folio = useFolio(reservationId);
  const folios = useReservationFolios(reservationId);
  const [dialog, setDialog] = useState<"charge" | "payment" | "reversal" | "split" | "transfer" | null>(null);
  const folioCount = folios.data?.length ?? 1;
  const data = folio.data;
  return (
    <Section
      title={t("hotel.folio.title")}
      aside={
        data ? (
          <span>
            {t("hotel.folio.balance")}: <Amount value={data.balance} /> {data.currency}
          </span>
        ) : null
      }
    >
      <ProblemAlert error={folio.error} />
      {data ? (
        <>
          <div className="toolbar-actions">
            <Can screen={SCREEN_FOLIOS} action="post">
              <Button size="small" icon="add" onClick={() => setDialog("charge")}>{t("hotel.folio.addCharge")}</Button>
            </Can>
            <Can screen={SCREEN_FOLIOS} action="post_nights">
              <ActionButton label={t("hotel.folio.postNights")} call={(rc) => (api) => createHotelService(api).postNights(reservationId, rc)} onDone={folio.reload} />
            </Can>
            <Can screen={SCREEN_PAYMENTS} action="take">
              <Button size="small" icon="money" onClick={() => setDialog("payment")}>{t("hotel.folio.takePayment")}</Button>
            </Can>
            <Can screen={SCREEN_FOLIOS} action="reverse_request">
              <Button size="small" icon="undo" onClick={() => setDialog("reversal")}>{t("hotel.folio.requestReversal")}</Button>
            </Can>
            <Can screen={SCREEN_FOLIOS} action="split">
              <Button size="small" icon="add" onClick={() => setDialog("split")} disabled={folioCount >= MAX_FOLIOS_PER_RESERVATION}>
                {t("hotel.folio.split")}
              </Button>
            </Can>
            <Can screen={SCREEN_FOLIOS} action="transfer">
              <Button size="small" icon="link" onClick={() => setDialog("transfer")} disabled={folioCount < 2}>{t("hotel.folio.transfer")}</Button>
            </Can>
          </div>
          <EntriesGrid entries={data.entries} />
          {folios.data && folios.data.length > 1 ? <SplitFoliosGrid folios={folios.data} reservationId={reservationId} /> : null}
          {data.reversals.length > 0 ? <ReversalsGrid reversals={data.reversals} folioId={data.id} entries={data.entries} /> : null}
          <OperationDialog open={dialog === "charge"} title={t("hotel.folio.addCharge")} onClose={() => setDialog(null)}>
            <ChargeForm reservationId={reservationId} onCancel={() => setDialog(null)} onDone={() => { setDialog(null); folio.reload(); }} />
          </OperationDialog>
          <OperationDialog open={dialog === "payment"} title={t("hotel.folio.takePayment")} onClose={() => setDialog(null)}>
            <PaymentForm reservationId={reservationId} currency={data.currency} onCancel={() => setDialog(null)} onDone={() => { setDialog(null); folio.reload(); }} />
          </OperationDialog>
          <OperationDialog open={dialog === "reversal"} title={t("hotel.folio.requestReversal")} onClose={() => setDialog(null)}>
            <ReversalForm folio={data} onCancel={() => setDialog(null)} onDone={() => { setDialog(null); folio.reload(); }} />
          </OperationDialog>
          <OperationDialog open={dialog === "split"} title={t("hotel.folio.split")} onClose={() => setDialog(null)}>
            <SplitForm reservationId={reservationId} onCancel={() => setDialog(null)} onDone={() => { setDialog(null); folios.reload(); }} />
          </OperationDialog>
          <OperationDialog open={dialog === "transfer"} title={t("hotel.folio.transfer")} onClose={() => setDialog(null)}>
            <TransferForm
              reservationId={reservationId}
              entries={data.entries}
              folios={folios.data ?? []}
              onCancel={() => setDialog(null)}
              onDone={() => { setDialog(null); folio.reload(); folios.reload(); }}
            />
          </OperationDialog>
        </>
      ) : null}
    </Section>
  );
}
