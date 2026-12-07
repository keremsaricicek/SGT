"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createAccountingService } from "../api/accountingService";
import type { Period } from "../api/types";
import { usePeriods } from "../hooks/useAccounting";
import { SCREEN_PERIOD } from "./screens";
import { PeriodReopenSection } from "./PeriodReopenSection";

const MONTHS = Array.from({ length: 12 }, (_, i) => i + 1);

function CloseForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const now = new Date();
  const [year, setYear] = useState(String(now.getFullYear()));
  const [month, setMonth] = useState(String(now.getMonth() === 0 ? 12 : now.getMonth()));
  const requestId = useRequestId(JSON.stringify([year, month]));
  return (
    <OperationForm
      submitLabel={t("acc.period.close")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const y = /^\d{4}$/.test(year.trim()) ? Number(year) : 0;
        return y > 0 ? (api) => createAccountingService(api).closePeriod(y, Number(month), requestId, reasonCode) : null;
      }}
    >
      <p className="info-note span-all">{t("acc.period.hint")}</p>
      <TextField label={t("acc.period.year")} inputMode="numeric" value={year} onChange={(e) => setYear(e.target.value)} required maxLength={4} />
      <SelectField label={t("acc.period.month")} value={month} onChange={(e) => setMonth(e.target.value)} required>
        {MONTHS.map((m) => (
          <option key={m} value={m}>
            {String(m).padStart(2, "0")}
          </option>
        ))}
      </SelectField>
    </OperationForm>
  );
}

function PeriodsContent() {
  const { t, locale } = useI18n();
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = usePeriods(token);
  return (
    <Page
      title={t("acc.period.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_PERIOD} action="close">
            <Button icon="lock" onClick={() => setOpen(true)}>{t("acc.period.close")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <DataGrid<Period>
          label={t("acc.period.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(p) => p.id}
          columns={[
            { key: "period", header: t("acc.period.period"), cell: (p) => `${p.year}-${String(p.month).padStart(2, "0")}` },
            { key: "lockedAt", header: t("acc.period.lockedAt"), cell: (p) => formatDateTime(locale, p.lockedAt) },
            { key: "lockedBy", header: t("acc.period.lockedBy"), cell: (p) => <code>{p.lockedBy.slice(0, 8)}</code> },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <PeriodReopenSection />
      <OperationDialog open={open} title={t("acc.period.close")} onClose={() => setOpen(false)}>
        <CloseForm
          onCancel={() => setOpen(false)}
          onDone={() => {
            setOpen(false);
            setToken((n) => n + 1);
          }}
        />
      </OperationDialog>
    </Page>
  );
}

export function PeriodsPage() {
  return (
    <ScreenGuard screen={SCREEN_PERIOD}>
      <PeriodsContent />
    </ScreenGuard>
  );
}
