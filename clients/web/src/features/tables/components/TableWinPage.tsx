"use client";

import { useState } from "react";
import { ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { TableWin } from "../api/tableService";
import { useTableWin } from "../hooks/useTables";
import { SCREEN_SESSION } from "./screens";

const DAY = 24 * 3600 * 1000;

function isoDay(offsetDays: number): string {
  return new Date(Date.now() + offsetDays * DAY).toISOString().slice(0, 10);
}

function WinContent() {
  const { t, locale } = useI18n();
  const [from, setFrom] = useState(() => isoDay(-7));
  const [to, setTo] = useState(() => isoDay(0));
  const [token, setToken] = useState(0);
  const valid = /^\d{4}-\d{2}-\d{2}$/.test(from) && /^\d{4}-\d{2}-\d{2}$/.test(to) && from <= to;
  const fromIso = `${from}T00:00:00Z`;
  const toIso = new Date(Date.parse(`${to}T00:00:00Z`) + DAY).toISOString();
  const win = useTableWin(valid ? fromIso : "", valid ? toIso : "", token);
  return (
    <Page title={t("tbl.winTitle")} actions={<Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>}>
      <Section>
        <div className="inline-form">
          <TextField label={t("common.from")} type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
          <TextField label={t("common.to")} type="date" value={to} onChange={(e) => setTo(e.target.value)} />
        </div>
        <p className="muted">{t("tbl.winHint")}</p>
      </Section>
      <ProblemAlert error={win.error} />
      <Section title={t("tbl.winTitle")} flush>
        <DataGrid<TableWin>
          label={t("tbl.winTitle")}
          rows={valid ? win.data : []}
          loading={win.loading && valid}
          rowKey={(w) => w.sessionId}
          columns={[
            { key: "table", header: t("tbl.table"), cell: (w) => <strong>{w.tableCode}</strong> },
            { key: "closed", header: t("tbl.closedAt"), cell: (w) => formatDateTime(locale, w.closedAt) },
            { key: "opening", header: t("tbl.openingStock"), align: "end", cell: (w) => <Amount value={w.openingStock} /> },
            { key: "closing", header: t("tbl.closingStock"), align: "end", cell: (w) => (w.closingStock == null ? "—" : <Amount value={w.closingStock} />) },
            { key: "fills", header: t("kind.TableFill"), align: "end", cell: (w) => <Amount value={w.fills} /> },
            { key: "credits", header: t("kind.TableCredit"), align: "end", cell: (w) => <Amount value={w.credits} /> },
            { key: "drop", header: t("tbl.drop"), align: "end", cell: (w) => <Amount value={w.drop} /> },
            { key: "win", header: `${t("tbl.win")} (${t("common.currency")})`, align: "end", cell: (w) => (w.win == null ? t("tbl.winUnknown") : <strong><Amount value={w.win} signed /> {w.currency}</strong>) },
          ]}
        />
      </Section>
    </Page>
  );
}

export function TableWinPage() {
  return (
    <ScreenGuard screen={SCREEN_SESSION}>
      <WinContent />
    </ScreenGuard>
  );
}
