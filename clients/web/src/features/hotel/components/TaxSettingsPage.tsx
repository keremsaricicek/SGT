"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { newRequestId } from "@/shared/format/decimal";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createTaxAndCasinoLinkService } from "../api/taxAndCasinoLinkService";
import type { TaxProposalView } from "../api/taxAndCasinoLinkService";

const SCREEN = "hotel.settings";
/** En fazla iki ondalıklı, 0–100 arası oran (sunucu kuralıyla uyumlu ön kontrol). */
const RATE = /^(100(\.0{1,2})?|\d{1,2}(\.\d{1,2})?)$/;

function ProposeForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [rate, setRate] = useState("");
  const [proposalId] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("hotel.tax.propose")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = rate.trim();
        return RATE.test(value) ? (api) => createTaxAndCasinoLinkService(api).proposeTaxRate(proposalId, value, reasonCode) : null;
      }}
    >
      <p className="info-note span-all">{t("hotel.tax.hint")}</p>
      <TextField label={t("hotel.tax.rate")} inputMode="decimal" value={rate} onChange={(e) => setRate(e.target.value)} required />
    </OperationForm>
  );
}

function TaxContent() {
  const { t } = useI18n();
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const current = useApiQuery(`hotel/settings/tax/current#${token}`, (api) =>
    createTaxAndCasinoLinkService(api).taxSettings(null).then((page) => page.defaultTaxRatePercent),
  );
  const list = useCursorList<TaxProposalView>(`hotel/settings/tax/proposals#${token}`, (api, cursor) =>
    createTaxAndCasinoLinkService(api)
      .taxSettings(cursor)
      .then((page) => ({ items: page.proposals, nextCursor: page.nextProposalCursor ?? null })),
  );
  const reload = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("hotel.tax.title")}
      meta={current.data !== undefined ? `${t("hotel.tax.current")}: ${String(current.data)} %` : null}
      actions={
        <>
          <Can screen={SCREEN} action="propose">
            <Button icon="add" onClick={() => setOpen(true)}>{t("hotel.tax.propose")}</Button>
          </Can>
          <Button icon="refresh" onClick={reload}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={current.error ?? list.error} />
      <Section flush title={t("hotel.tax.proposals")}>
        <DataGrid<TaxProposalView>
          label={t("hotel.tax.proposals")}
          rows={list.items}
          loading={list.loading}
          rowKey={(p) => p.id}
          columns={[
            { key: "rate", header: t("hotel.tax.rate"), align: "end", cell: (p) => `${String(p.ratePercent)} %` },
            { key: "status", header: t("common.status"), cell: (p) => <StatusBadge status={p.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (p) =>
                p.status === "Pending" ? (
                  <Can screen={SCREEN} action="approve">
                    <span className="row-actions">
                      <ActionButton label={t("common.approve")} variant="primary" call={(rc) => (api) => createTaxAndCasinoLinkService(api).decideTaxRate(p.id, true, rc)} onDone={reload} />
                      <ActionButton label={t("common.reject")} call={(rc) => (api) => createTaxAndCasinoLinkService(api).decideTaxRate(p.id, false, rc)} onDone={reload} />
                    </span>
                  </Can>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("hotel.tax.propose")} onClose={() => setOpen(false)}>
        <ProposeForm
          onCancel={() => setOpen(false)}
          onDone={() => {
            setOpen(false);
            reload();
          }}
        />
      </OperationDialog>
    </Page>
  );
}

export function TaxSettingsPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <TaxContent />
    </ScreenGuard>
  );
}
