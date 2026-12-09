"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate, formatDateTime, todayLocal } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createHotelService } from "../api/hotelService";
import type { NightAuditScheduleView, NightAuditView } from "../api/hotelService";
import { useNightAudits } from "../hooks/useHotel";
import { SCREEN_NIGHT_AUDIT } from "./screens";

function RunAuditForm({ onCancel, onDone }: { onCancel: () => void; onDone: (result: NightAuditView) => void }) {
  const { t } = useI18n();
  const [businessDate, setBusinessDate] = useState(todayLocal());
  return (
    <OperationForm
      submitLabel={t("hotel.night.run")}
      onCancel={onCancel}
      onDone={(result) => onDone(result as NightAuditView)}
      build={(reasonCode) =>
        businessDate ? (api) => createHotelService(api).runNightAudit({ businessDate, reasonCode }) : null
      }
    >
      <TextField label={t("hotel.night.businessDate")} type="date" value={businessDate} onChange={(e) => setBusinessDate(e.target.value)} required />
      <p className="span-all muted">{t("hotel.night.hint")}</p>
    </OperationForm>
  );
}

/** Zamanlayıcı ayarı: mevcut değer açılışta yüklenir, form alanları o değerle başlar. */
function ScheduleFields({ initial, onCancel, onDone }: { initial: NightAuditScheduleView; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [enabled, setEnabled] = useState(initial.enabled ? "true" : "false");
  const [runAt, setRunAt] = useState(initial.runAt);
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (runAt ? (api) => createHotelService(api).configureNightAudit({ enabled: enabled === "true", runAt, reasonCode }) : null)}
    >
      <SelectField label={t("hotel.night.schedule.enabled")} value={enabled} onChange={(e) => setEnabled(e.target.value)} required>
        <option value="true">{t("hotel.night.schedule.on")}</option>
        <option value="false">{t("hotel.night.schedule.off")}</option>
      </SelectField>
      <TextField label={t("hotel.night.schedule.runAt")} type="time" value={runAt} onChange={(e) => setRunAt(e.target.value)} required />
      <p className="span-all muted">{t("hotel.night.schedule.hint")}</p>
    </OperationForm>
  );
}

function ScheduleForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const current = useApiQuery("hotel/night-audit-settings", (api) => createHotelService(api).nightAuditSettings());
  if (!current.data) return <ProblemAlert error={current.error} />;
  return <ScheduleFields key={`${current.data.enabled}|${current.data.runAt}`} initial={current.data} onCancel={onCancel} onDone={onDone} />;
}

function NightAuditContent() {
  const { t, locale } = useI18n();
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const [configuring, setConfiguring] = useState(false);
  const [last, setLast] = useState<NightAuditView | null>(null);
  const list = useNightAudits(token);
  const refresh = () => setToken((n) => n + 1);

  return (
    <Page
      title={t("screen.hotel.night_audit")}
      actions={
        <>
          <Can screen={SCREEN_NIGHT_AUDIT} action="configure">
            <Button size="small" icon="settings" onClick={() => setConfiguring(true)}>{t("hotel.night.schedule")}</Button>
          </Can>
          <Can screen={SCREEN_NIGHT_AUDIT} action="run">
            <Button size="small" icon="refresh" onClick={() => setOpen(true)}>{t("hotel.night.run")}</Button>
          </Can>
        </>
      }
    >
      <ProblemAlert error={list.error} />
      {last ? (
        <Section title={t("hotel.night.summary")}>
          <p>
            {t("hotel.night.summaryText", {
              date: formatDate(locale, last.businessDate),
              stays: last.staysProcessed,
              nights: last.nightsPosted,
              noShows: last.noShows,
            })}
          </p>
          {last.alreadyClosed ? <p className="muted">{t("hotel.night.alreadyClosed")}</p> : null}
        </Section>
      ) : null}
      <Section title={t("hotel.night.history")} flush>
        <DataGrid<NightAuditView>
          label={t("hotel.night.history")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.businessDate}
          columns={[
            { key: "date", header: t("hotel.night.businessDate"), cell: (x) => formatDate(locale, x.businessDate) },
            { key: "stays", header: t("hotel.night.stays"), align: "end", cell: (x) => x.staysProcessed },
            { key: "nights", header: t("hotel.night.nights"), align: "end", cell: (x) => x.nightsPosted },
            { key: "noShows", header: t("hotel.night.noShows"), align: "end", cell: (x) => x.noShows },
            { key: "closed", header: t("hotel.night.closedAt"), cell: (x) => formatDateTime(locale, x.closedAt) },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={configuring} title={t("hotel.night.schedule")} onClose={() => setConfiguring(false)}>
        <ScheduleForm
          onCancel={() => setConfiguring(false)}
          onDone={() => {
            setConfiguring(false);
            refresh();
          }}
        />
      </OperationDialog>
      <OperationDialog open={open} title={t("hotel.night.run")} onClose={() => setOpen(false)}>
        <RunAuditForm
          onCancel={() => setOpen(false)}
          onDone={(result) => {
            setOpen(false);
            setLast(result);
            refresh();
          }}
        />
      </OperationDialog>
    </Page>
  );
}

export function NightAuditPage() {
  return (
    <ScreenGuard screen={SCREEN_NIGHT_AUDIT}>
      <NightAuditContent />
    </ScreenGuard>
  );
}
