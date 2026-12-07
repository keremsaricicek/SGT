"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate, formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createHotelService } from "../api/hotelService";
import type { InvoiceSummaryView } from "../api/hotelService";
import { useInvoice, useInvoices } from "../hooks/useHotel";
import { PaymentEntryField, ReservationField } from "./HotelPickers";
import { SCREEN_INVOICES } from "./screens";

function IssueInvoiceForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [reservationId, setReservationId] = useState("");
  const [billToName, setBillToName] = useState("");
  const [billToTaxNo, setBillToTaxNo] = useState("");
  const invoiceId = useRequestId(JSON.stringify([reservationId, billToName, billToTaxNo]));
  return (
    <OperationForm
      submitLabel={t("hotel.invoice.issue")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        reservationId && billToName.trim()
          ? (api) =>
              createHotelService(api).issueInvoice(reservationId, {
                invoiceId,
                billToName: billToName.trim(),
                billToTaxNo: billToTaxNo.trim() || null,
                reasonCode,
              })
          : null
      }
    >
      <ReservationField value={reservationId} onChange={setReservationId} />
      <TextField label={t("hotel.invoice.billToName")} value={billToName} onChange={(e) => setBillToName(e.target.value)} required />
      <TextField label={t("hotel.invoice.billToTaxNo")} value={billToTaxNo} onChange={(e) => setBillToTaxNo(e.target.value)} />
    </OperationForm>
  );
}

function IssueReceiptForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [reservationId, setReservationId] = useState("");
  const [entryId, setEntryId] = useState("");
  const [billToName, setBillToName] = useState("");
  const invoiceId = useRequestId(JSON.stringify([reservationId, entryId, billToName]));
  return (
    <OperationForm
      submitLabel={t("hotel.receipt.issue")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        reservationId && entryId
          ? (api) =>
              createHotelService(api).issueReceipt(reservationId, entryId, {
                invoiceId,
                billToName: billToName.trim() || null,
                reasonCode,
              })
          : null
      }
    >
      <ReservationField value={reservationId} onChange={(id) => { setReservationId(id); setEntryId(""); }} />
      {reservationId ? <PaymentEntryField reservationId={reservationId} value={entryId} onChange={setEntryId} /> : null}
      <TextField label={t("hotel.invoice.billToName")} value={billToName} onChange={(e) => setBillToName(e.target.value)} />
    </OperationForm>
  );
}

function InvoiceDetail({ invoiceId }: { invoiceId: string }) {
  const { t, locale } = useI18n();
  const invoice = useInvoice(invoiceId);
  const data = invoice.data;
  return (
    <>
      <ProblemAlert error={invoice.error} />
      {data ? (
        <>
          <dl className="props">
            <dt>{t("hotel.invoice.number")}</dt>
            <dd>{data.number}</dd>
            <dt>{t("hotel.invoice.kind")}</dt>
            <dd>{label(t, `hotel.invoice.kind.${data.kind}`)}</dd>
            <dt>{t("hotel.invoice.date")}</dt>
            <dd>{formatDate(locale, data.businessDate)}</dd>
            <dt>{t("hotel.invoice.billToName")}</dt>
            <dd>{data.billToName}</dd>
            <dt>{t("hotel.invoice.billToTaxNo")}</dt>
            <dd>{data.billToTaxNo ?? t("common.none")}</dd>
            <dt>{t("hotel.reservation.arrival")}</dt>
            <dd>{formatDate(locale, data.arrival)}</dd>
            <dt>{t("hotel.reservation.departure")}</dt>
            <dd>{formatDate(locale, data.departure)}</dd>
            <dt>{t("hotel.room")}</dt>
            <dd>{data.roomNumber ?? "—"}</dd>
            <dt>{t("common.time")}</dt>
            <dd>{formatDateTime(locale, data.issuedAt)}</dd>
          </dl>
          <DataGrid
            label={t("hotel.invoice.lines")}
            rows={data.lines}
            rowKey={(x) => String(x.no)}
            density="compact"
            columns={[
              { key: "desc", header: t("common.note"), className: "wrap", cell: (x) => x.description },
              { key: "qty", header: t("hotel.invoice.quantity"), align: "end", cell: (x) => x.quantity },
              { key: "gross", header: t("hotel.invoice.gross"), align: "end", cell: (x) => <Amount value={x.gross} /> },
              { key: "rate", header: t("hotel.taxRate"), align: "end", cell: (x) => `%${x.taxRatePercent}` },
              { key: "tax", header: t("hotel.folio.tax"), align: "end", cell: (x) => <Amount value={x.tax} /> },
              { key: "net", header: t("hotel.invoice.net"), align: "end", cell: (x) => <Amount value={x.net} /> },
            ]}
          />
          <p>
            {t("hotel.invoice.totals")}: <Amount value={data.gross} /> <span className="muted">{data.currency}</span> · {t("hotel.folio.tax")}{" "}
            <Amount value={data.tax} /> · {t("hotel.invoice.net")} <Amount value={data.net} />
          </p>
        </>
      ) : null}
    </>
  );
}

function InvoicesContent() {
  const { t, locale } = useI18n();
  const [token, setToken] = useState(0);
  const [dialog, setDialog] = useState<"invoice" | "receipt" | null>(null);
  const [detailId, setDetailId] = useState<string | null>(null);
  const list = useInvoices(token);
  const refresh = () => setToken((n) => n + 1);

  return (
    <Page
      title={t("screen.hotel.invoices")}
      actions={
        <Can screen={SCREEN_INVOICES} action="issue">
          <Button size="small" icon="receipt" onClick={() => setDialog("invoice")}>{t("hotel.invoice.issue")}</Button>
          <Button size="small" icon="money" onClick={() => setDialog("receipt")}>{t("hotel.receipt.issue")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <DataGrid<InvoiceSummaryView>
          label={t("screen.hotel.invoices")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "number", header: t("hotel.invoice.number"), cell: (x) => x.number },
            { key: "kind", header: t("hotel.invoice.kind"), cell: (x) => label(t, `hotel.invoice.kind.${x.kind}`) },
            { key: "date", header: t("hotel.invoice.date"), cell: (x) => formatDate(locale, x.businessDate) },
            { key: "bill", header: t("hotel.invoice.billToName"), className: "wrap", cell: (x) => x.billToName },
            { key: "gross", header: t("hotel.invoice.gross"), align: "end", cell: (x) => <><span className="muted">{x.currency}</span> <Amount value={x.gross} /></> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => (
                <Button size="small" onClick={() => setDetailId(x.id)}>{t("common.details")}</Button>
              ),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={dialog === "invoice"} title={t("hotel.invoice.issue")} onClose={() => setDialog(null)}>
        <IssueInvoiceForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); refresh(); }} />
      </OperationDialog>
      <OperationDialog open={dialog === "receipt"} title={t("hotel.receipt.issue")} onClose={() => setDialog(null)}>
        <IssueReceiptForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); refresh(); }} />
      </OperationDialog>
      <OperationDialog open={detailId !== null} title={t("hotel.invoice.detail")} onClose={() => setDetailId(null)}>
        {detailId ? <InvoiceDetail invoiceId={detailId} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function InvoicesPage() {
  return (
    <ScreenGuard screen={SCREEN_INVOICES}>
      <InvoicesContent />
    </ScreenGuard>
  );
}
