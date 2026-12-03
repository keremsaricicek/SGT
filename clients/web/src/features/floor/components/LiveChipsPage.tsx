"use client";

import { useState } from "react";
import { ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime, formatInteger } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { SeatChips } from "../api/floorService";
import { sortSeats } from "../api/floorService";
import { useFloorTables, useRefreshTicker, useTableChips } from "../hooks/useFloor";
import { SCREEN_CHIPS } from "./screens";

const REFRESH_MS = 5000;

function LiveChipsContent() {
  const { t, locale } = useI18n();
  const [tableId, setTableId] = useState("");
  const [auto, setAuto] = useState(true);
  const [tick, bump] = useRefreshTicker(auto && tableId !== "", REFRESH_MS);
  const tables = useFloorTables();
  const chips = useTableChips(tableId, tick);
  const data = chips.data;
  const seats = sortSeats(data?.players ?? []);

  return (
    <Page
      title={t("liveChips.title")}
      meta={data ? <>{data.code} · {data.currency} <Badge tone={data.isOpen ? "success" : "neutral"}>{data.isOpen ? t("liveChips.open") : t("liveChips.closed")}</Badge></> : null}
    >
      <ProblemAlert error={tables.error ?? chips.error} />
      <Section>
        <div className="inline-form">
          <SelectField label={t("inspector.table")} value={tableId} onChange={(e) => setTableId(e.target.value)}>
            <option value="">—</option>
            {(tables.data ?? []).map((x) => (
              <option key={x.tableId} value={x.tableId}>
                {x.code} · {x.gameType} · {x.currency}
              </option>
            ))}
          </SelectField>
          <label className="check">
            <input type="checkbox" checked={auto} onChange={(e) => setAuto(e.target.checked)} />
            {t("liveChips.auto", { seconds: REFRESH_MS / 1000 })}
          </label>
          <button type="button" className="btn" onClick={bump} disabled={!tableId}>
            {t("common.refresh")}
          </button>
        </div>
      </Section>
      {data ? (
        <div className="figures">
          <div className="figure">
            <span>{t("liveChips.openingStock")}</span>
            <strong className="tabular"><Amount value={data.openingStock} /></strong>
          </div>
          <div className="figure">
            <span>{t("liveChips.houseResult")}</span>
            <strong className="tabular"><Amount value={data.houseResult} signed /></strong>
          </div>
          <div className="figure">
            <span>{t("liveChips.players")}</span>
            <strong className="tabular">{formatInteger(locale, seats.length)}</strong>
          </div>
        </div>
      ) : null}
      <Section title={t("inspector.seats")} flush>
        <DataGrid<SeatChips>
          label={t("liveChips.title")}
          rows={tableId ? seats : []}
          loading={chips.loading && !!tableId}
          rowKey={(s) => s.ratingId}
          columns={[
            { key: "seat", header: t("inspector.seat"), align: "end", cell: (s) => s.seat ?? "—" },
            { key: "player", header: t("players.number"), cell: (s) => s.playerNumber ?? "—" },
            { key: "opening", header: t("liveChips.opening"), align: "end", cell: (s) => <Amount value={s.openingChips} /> },
            { key: "front", header: t("inspector.chipsInFront"), align: "end", cell: (s) => <strong><Amount value={s.chipsInFront} /></strong> },
            { key: "wagered", header: t("liveChips.wagered"), align: "end", cell: (s) => <Amount value={s.totalWagered} /> },
            { key: "hands", header: t("inspector.hands"), align: "end", cell: (s) => formatInteger(locale, s.handCount) },
            { key: "last", header: t("liveChips.lastEntry"), cell: (s) => formatDateTime(locale, s.lastEntryAt) },
          ]}
        />
      </Section>
    </Page>
  );
}

export function LiveChipsPage() {
  return (
    <ScreenGuard screen={SCREEN_CHIPS}>
      <LiveChipsContent />
    </ScreenGuard>
  );
}
