"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate, todayLocal } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { Birthday, BirthdaysPublished } from "../api/playerCareService";
import { BIRTHDAY_DAY_CHOICES, createPlayerCareService } from "../api/playerCareService";
import { useBirthdays } from "../hooks/usePlayerCare";

const SCREEN = "player.birthdays";

function BirthdaysContent() {
  const { t, locale } = useI18n();
  const [from, setFrom] = useState(todayLocal);
  const [days, setDays] = useState<number>(7);
  const [token, setToken] = useState(0);
  const [publishing, setPublishing] = useState(false);
  const [result, setResult] = useState<BirthdaysPublished | null>(null);
  const [date, setDate] = useState(todayLocal);
  const list = useBirthdays(from, days, token);
  return (
    <Page
      title={t("birthdays.title")}
      actions={
        <>
          <Can screen={SCREEN} action="publish">
            <Button onClick={() => setPublishing(true)}>{t("birthdays.publish")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error} />
      {result ? (
        <p className="info-note">
          {t("birthdays.published", { date: formatDate(locale, result.date), published: String(result.published), already: String(result.alreadyPublished) })}
        </p>
      ) : null}
      <Section>
        <div className="inline-form">
          <TextField label={t("common.from")} type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
          <SelectField label={t("birthdays.days")} value={String(days)} onChange={(e) => setDays(Number(e.target.value))}>
            {BIRTHDAY_DAY_CHOICES.map((d) => <option key={d} value={d}>{t("birthdays.nDays", { n: d })}</option>)}
          </SelectField>
        </div>
      </Section>
      <Section title={t("birthdays.upcoming")} flush>
        <DataGrid<Birthday>
          label={t("birthdays.title")}
          rows={list.data}
          loading={list.loading}
          rowKey={(b) => `${b.date}-${b.playerId}`}
          columns={[
            { key: "date", header: t("common.date"), cell: (b) => formatDate(locale, b.date) },
            { key: "no", header: t("players.number"), cell: (b) => <code>{b.playerNumber}</code> },
            { key: "name", header: t("common.player"), cell: (b) => `${b.lastName}, ${b.firstName}` },
            { key: "host", header: t("host.host"), cell: (b) => (b.hostUserId ? <code>{b.hostUserId.slice(0, 8)}</code> : "—") },
          ]}
        />
      </Section>
      <OperationDialog open={publishing} title={t("birthdays.publish")} onClose={() => setPublishing(false)}>
        <OperationForm
          submitLabel={t("birthdays.publish")}
          onCancel={() => setPublishing(false)}
          onDone={(r) => {
            setResult((r as BirthdaysPublished) ?? null);
            setPublishing(false);
          }}
          build={(reasonCode) => (date ? (api) => createPlayerCareService(api).publishBirthdays(date, reasonCode) : null)}
        >
          <TextField label={t("common.date")} type="date" value={date} onChange={(e) => setDate(e.target.value)} required />
        </OperationForm>
      </OperationDialog>
    </Page>
  );
}

export function BirthdaysPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <BirthdaysContent />
    </ScreenGuard>
  );
}
