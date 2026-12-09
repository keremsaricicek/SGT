"use client";

import { useState } from "react";
import { ScreenGuard } from "@/shared/access/AccessProvider";
import { formatAmount, formatDate, formatInteger, todayLocal } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createSlotService } from "../api/slotService";
import type { SlotCurrencyTotal, SlotPerformanceRow } from "../api/slotService";
import { validPerformanceRange } from "../api/slotRules";
import { useSlotMachines } from "../hooks/useSlot";
import { SCREEN_PERFORMANCE } from "../screens";
import { MachineSelectField } from "./MachineSelectField";

function daysAgo(days: number): string {
  return todayLocal(new Date(Date.now() - days * 86_400_000));
}

/** Gerçek hold: sunucu değeri (giren 0 ise null). Gösterim dışında hesap yapılmaz. */
function holdText(locale: "tr" | "en", value: number | string | null): string {
  return value === null ? "—" : `${formatAmount(locale, value)} %`;
}

function PerformanceContent({ from, to, machineId }: { from: string; to: string; machineId: string }) {
  const { t, locale } = useI18n();
  const report = useApiQuery(`slot/performance/${from}/${to}/${machineId}`, (api) =>
    createSlotService(api).performance(from, to, machineId || null),
  );
  return (
    <>
      <ProblemAlert error={report.error} />
      <Section title={t("slot.perf.machineDays")} flush>
        <DataGrid<SlotPerformanceRow>
          label={t("slot.perf.machineDays")}
          rows={report.data?.rows}
          loading={report.loading}
          rowKey={(r) => `${r.machineId}-${r.date}-${r.currency}`}
          columns={[
            { key: "date", header: t("common.date"), cell: (r) => formatDate(locale, r.date) },
            { key: "asset", header: t("slot.inventory.assetNumber"), cell: (r) => <strong>{r.assetNumber}</strong> },
            { key: "currency", header: t("common.currency"), cell: (r) => r.currency },
            { key: "in", header: t("slot.perf.coinIn"), align: "end", cell: (r) => <Amount value={r.coinIn} /> },
            { key: "out", header: t("slot.perf.coinOut"), align: "end", cell: (r) => <Amount value={r.coinOut} /> },
            { key: "jackpot", header: t("slot.perf.jackpot"), align: "end", cell: (r) => <Amount value={r.jackpot} /> },
            { key: "win", header: t("slot.perf.win"), align: "end", cell: (r) => <Amount value={r.win} signed /> },
            { key: "games", header: t("slot.perf.games"), align: "end", cell: (r) => formatInteger(locale, r.gamesPlayed) },
            { key: "drop", header: t("slot.perf.drop"), align: "end", cell: (r) => <Amount value={r.drop} /> },
            { key: "hold", header: t("slot.perf.actualHold"), align: "end", cell: (r) => holdText(locale, r.holdPercent) },
            { key: "theo", header: t("slot.perf.theoreticalWin"), align: "end", cell: (r) => <Amount value={r.theoreticalWin} /> },
            { key: "variance", header: t("slot.perf.variance"), align: "end", cell: (r) => <Amount value={r.variance} signed /> },
          ]}
        />
      </Section>
      <Section title={t("slot.perf.totals")} flush>
        <DataGrid<SlotCurrencyTotal>
          label={t("slot.perf.totals")}
          rows={report.data?.totals}
          loading={report.loading}
          rowKey={(r) => r.currency}
          columns={[
            { key: "currency", header: t("common.currency"), cell: (r) => r.currency },
            { key: "in", header: t("slot.perf.coinIn"), align: "end", cell: (r) => <Amount value={r.coinIn} /> },
            { key: "out", header: t("slot.perf.coinOut"), align: "end", cell: (r) => <Amount value={r.coinOut} /> },
            { key: "jackpot", header: t("slot.perf.jackpot"), align: "end", cell: (r) => <Amount value={r.jackpot} /> },
            { key: "win", header: t("slot.perf.win"), align: "end", cell: (r) => <Amount value={r.win} signed /> },
            { key: "games", header: t("slot.perf.games"), align: "end", cell: (r) => formatInteger(locale, r.gamesPlayed) },
            { key: "drop", header: t("slot.perf.drop"), align: "end", cell: (r) => <Amount value={r.drop} /> },
            { key: "hold", header: t("slot.perf.actualHold"), align: "end", cell: (r) => holdText(locale, r.holdPercent) },
            { key: "theo", header: t("slot.perf.theoreticalWin"), align: "end", cell: (r) => <Amount value={r.theoreticalWin} /> },
            { key: "variance", header: t("slot.perf.variance"), align: "end", cell: (r) => <Amount value={r.variance} signed /> },
          ]}
        />
      </Section>
    </>
  );
}

function PerformanceView() {
  const { t } = useI18n();
  const machines = useSlotMachines(0);
  const [draft, setDraft] = useState({ from: daysAgo(6), to: daysAgo(0), machineId: "" });
  const [query, setQuery] = useState<{ from: string; to: string; machineId: string } | null>(null);
  const valid = validPerformanceRange(draft.from, draft.to);
  return (
    <Page title={t("slot.title.performance")}>
      <p className="info-note">{t("slot.perf.note")}</p>
      <ProblemAlert error={machines.error} />
      <Section>
        <form
          className="form-grid"
          onSubmit={(e) => {
            e.preventDefault();
            if (valid) setQuery({ ...draft });
          }}
          noValidate
        >
          <TextField label={t("common.from")} type="date" value={draft.from} onChange={(e) => setDraft({ ...draft, from: e.target.value })} required />
          <TextField label={t("common.to")} type="date" value={draft.to} onChange={(e) => setDraft({ ...draft, to: e.target.value })} required />
          <MachineSelectField machines={machines.data} value={draft.machineId} onChange={(machineId) => setDraft({ ...draft, machineId })} allowAll />
          <div className="form-actions">
            <Button type="submit" variant="primary" icon="chart" disabled={!valid}>
              {t("slot.perf.show")}
            </Button>
          </div>
        </form>
        {!valid ? <p className="field-error">{t("slot.perf.rangeInvalid")}</p> : null}
      </Section>
      {query ? (
        <PerformanceContent from={query.from} to={query.to} machineId={query.machineId} />
      ) : (
        <p className="muted">{t("slot.perf.prompt")}</p>
      )}
    </Page>
  );
}

export function SlotPerformancePage() {
  return (
    <ScreenGuard screen={SCREEN_PERFORMANCE}>
      <PerformanceView />
    </ScreenGuard>
  );
}
