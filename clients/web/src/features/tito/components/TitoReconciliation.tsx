"use client";

import { useState } from "react";
import { formatInteger } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { Amount, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createTitoService } from "../api/titoService";
import type { TitoReconciliationLine } from "../api/titoService";
import { dayRangeIso, todayDate } from "../api/titoRules";

type Range = { readonly from: string; readonly to: string };

/** Mutabakat: seçilen gün aralığında para birimi bazında basılan, bozdurulan, iptal ve açık bakiye satırları. */
export function TitoReconciliation() {
  const { t, locale } = useI18n();
  const [draft, setDraft] = useState<Range>(() => ({ from: todayDate(), to: todayDate() }));
  const [range, setRange] = useState<Range | null>(null);
  const iso = range ? dayRangeIso(range.from, range.to) : null;
  const report = useApiQuery(iso ? `slot/tito/reconciliation#${iso.from}#${iso.to}` : null, (api) =>
    createTitoService(api).reconciliation(iso?.from ?? "", iso?.to ?? ""),
  );
  const amount = (key: string, line: TitoReconciliationLine) => <Amount value={line[key as keyof TitoReconciliationLine] as number | string} />;

  return (
    <Section title={t("tito.tabs.reconciliation")} flush>
      <form
        className="grid-filter"
        onSubmit={(e) => {
          e.preventDefault();
          if (dayRangeIso(draft.from, draft.to)) setRange(draft);
        }}
      >
        <TextField label={t("common.from")} type="date" required value={draft.from} onChange={(e) => setDraft({ ...draft, from: e.target.value })} />
        <TextField label={t("common.to")} type="date" required value={draft.to} onChange={(e) => setDraft({ ...draft, to: e.target.value })} />
        <Button type="submit" icon="refresh">{t("tito.reconciliation.run")}</Button>
      </form>
      <ProblemAlert error={report.error} />
      <DataGrid<TitoReconciliationLine>
        label={t("tito.tabs.reconciliation")}
        rows={range ? report.data : []}
        loading={report.loading}
        rowKey={(l) => l.currency}
        columns={[
          { key: "currency", header: t("common.currency"), cell: (l) => l.currency },
          { key: "issuedCount", header: t("tito.reconciliation.col.issuedCount"), align: "end", cell: (l) => formatInteger(locale, l.issuedCount) },
          { key: "issued", header: t("tito.reconciliation.col.issued"), align: "end", cell: (l) => amount("issued", l) },
          { key: "redeemedAtCage", header: t("tito.reconciliation.col.redeemedAtCage"), align: "end", cell: (l) => amount("redeemedAtCage", l) },
          { key: "redeemedAtMachine", header: t("tito.reconciliation.col.redeemedAtMachine"), align: "end", cell: (l) => amount("redeemedAtMachine", l) },
          { key: "voided", header: t("tito.reconciliation.col.voided"), align: "end", cell: (l) => amount("voided", l) },
          { key: "expired", header: t("tito.reconciliation.col.expired"), align: "end", cell: (l) => amount("expired", l) },
          { key: "redeemPending", header: t("tito.reconciliation.col.redeemPending"), align: "end", cell: (l) => amount("redeemPending", l) },
          { key: "voidPending", header: t("tito.reconciliation.col.voidPending"), align: "end", cell: (l) => amount("voidPending", l) },
          { key: "outstanding", header: t("tito.reconciliation.col.outstanding"), align: "end", cell: (l) => amount("outstanding", l) },
          { key: "overdue", header: t("tito.reconciliation.col.overdue"), align: "end", cell: (l) => amount("overdue", l) },
          {
            key: "balanced",
            header: t("tito.reconciliation.col.balance"),
            cell: (l) => (l.balanced ? <Badge tone="success">{t("tito.reconciliation.balanced")}</Badge> : <Badge tone="danger">{t("tito.reconciliation.unbalanced")}</Badge>),
          },
        ]}
      />
    </Section>
  );
}
