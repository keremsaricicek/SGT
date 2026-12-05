"use client";

import { useRef, useState } from "react";
import { ScreenGuard } from "@/shared/access/AccessProvider";
import { formatAmount, formatDate, formatDateTime, formatInteger } from "@/shared/format/format";
import { useRefreshTicker } from "@/shared/hooks/useRefreshTicker";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { LiveFloor } from "../api/reportsService";
import { LIVE_TABLE_PAGE_SIZE, freshness } from "../api/reportsService";
import { useLiveFloor } from "../hooks/useReports";

const SCREEN = "report.live_floor";
export const LIVE_REFRESH_MS = 10_000;

function Tile({ label, value, tone }: { label: string; value: string; tone?: "in" | "out" }) {
  return (
    <div className="tv-tile">
      <span>{label}</span>
      <strong className={tone === "in" ? "amount-in" : tone === "out" ? "amount-out" : undefined}>{value}</strong>
    </div>
  );
}

function signTone(value: number | string): "in" | "out" | undefined {
  const n = Number(value);
  return n > 0 ? "in" : n < 0 ? "out" : undefined;
}

function Board({ view, page, onPage }: { view: LiveFloor; page: number; onPage: (page: number) => void }) {
  const { t, locale } = useI18n();
  const int = (v: number | string) => formatInteger(locale, v);
  const pageInfo = view.tablePage;
  const pages = Math.max(1, Math.ceil(Number(pageInfo.total) / Number(pageInfo.pageSize || LIVE_TABLE_PAGE_SIZE)));
  return (
    <>
      {!view.floorAvailable ? <p className="tv-note">{t("liveFloor.noFloor")}</p> : null}
      <div className="tv-columns">
        <section className="tv-group" aria-label={t("liveFloor.tables")}>
          <h2>{t("liveFloor.tables")}</h2>
          <div className="tv-tiles">
            <Tile label={t("liveFloor.openTables")} value={int(view.tables.openTables)} />
            <Tile label={t("liveFloor.seatedPlayers")} value={`${int(view.tables.seatedPlayers)} / ${int(view.tables.seats)}`} />
            <Tile label={t("liveFloor.occupancy")} value={`${formatAmount(locale, view.tables.occupancyPercent)} %`} />
          </div>
        </section>
        <section className="tv-group" aria-label={t("liveFloor.slots")}>
          <h2>{t("liveFloor.slots")}</h2>
          <div className="tv-tiles">
            <Tile label={t("liveFloor.slotPlaying")} value={int(view.slots.playing)} />
            <Tile label={t("liveFloor.slotIdle")} value={int(view.slots.idle)} />
            <Tile label={t("liveFloor.slotOffline")} value={int(view.slots.offline)} />
          </div>
        </section>
        <section className="tv-group" aria-label={t("liveFloor.cage")}>
          <h2>{t("liveFloor.cage")}</h2>
          <div className="tv-tiles">
            <Tile label={t("daily.shiftsOpen")} value={int(view.cage.shiftsOpen)} />
            <Tile label={t("daily.reversals")} value={int(view.cage.reversals)} />
            <Tile label={t("liveFloor.retryable")} value={int(view.cage.retryableHandResults)} />
          </div>
        </section>
      </div>
      {view.figures.map((f) => (
        <section key={f.currency} className="tv-group" aria-label={f.currency}>
          <h2>{t("liveFloor.result", { currency: f.currency })}</h2>
          <div className="tv-tiles six">
            <Tile label={t("liveFloor.liveResult")} value={formatAmount(locale, f.liveResult)} tone={signTone(f.liveResult)} />
            <Tile label={t("liveFloor.slotResult")} value={formatAmount(locale, f.slotResult)} tone={signTone(f.slotResult)} />
            <Tile label={t("liveFloor.profitLoss")} value={formatAmount(locale, f.profitLoss)} tone={signTone(f.profitLoss)} />
            <Tile label={t("daily.chipSales")} value={formatAmount(locale, f.chipSales)} />
            <Tile label={t("liveFloor.hourlyWin")} value={formatAmount(locale, f.hourlyWinEstimate)} tone={signTone(f.hourlyWinEstimate)} />
            <Tile label={t("liveFloor.hourlyDrop")} value={formatAmount(locale, f.hourlyDropEstimate)} />
          </div>
        </section>
      ))}
      <section className="tv-group" aria-label={t("liveFloor.tableList")}>
        <h2>
          {t("liveFloor.tableList")}
          <span className="tv-pager">
            <Button size="small" variant="ghost" disabled={page <= 1} onClick={() => onPage(page - 1)}>{t("liveFloor.prev")}</Button>
            {page} / {pages}
            <Button size="small" variant="ghost" disabled={page >= pages} onClick={() => onPage(page + 1)}>{t("liveFloor.next")}</Button>
          </span>
        </h2>
        <table className="tv-grid">
          <thead>
            <tr>
              <th scope="col">{t("liveFloor.table")}</th>
              <th scope="col">{t("common.currency")}</th>
              <th scope="col" className="num">{t("liveFloor.players")}</th>
              <th scope="col" className="num">{t("inspector.chipsInFront")}</th>
              <th scope="col" className="num">{t("liveChips.wagered")}</th>
            </tr>
          </thead>
          <tbody>
            {pageInfo.items.length === 0 ? (
              <tr><td colSpan={5} className="empty">{t("common.noRecords")}</td></tr>
            ) : (
              pageInfo.items.map((row) => (
                <tr key={`${row.tableCode}-${row.currency}`}>
                  <td><strong>{row.tableCode}</strong></td>
                  <td>{row.currency}</td>
                  <td className="num">{int(row.players)} / {int(row.seats)}</td>
                  <td className="num">{formatAmount(locale, row.chipsInFront)}</td>
                  <td className="num">{formatAmount(locale, row.playedAmount)}</td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </section>
    </>
  );
}

function LiveFloorContent() {
  const { t, locale } = useI18n();
  const boardRef = useRef<HTMLDivElement>(null);
  const [page, setPage] = useState(1);
  const [auto, setAuto] = useState(true);
  const [tick, bump] = useRefreshTicker(auto, LIVE_REFRESH_MS);
  const live = useLiveFloor(page, LIVE_TABLE_PAGE_SIZE, tick);
  const view = live.data;
  const stale = freshness(view, live.error !== undefined) === "stale";
  return (
    <div ref={boardRef} className="tv-board" data-theme="dark">
      <header className="tv-head">
        <div>
          <h1>{t("liveFloor.title")}</h1>
          {view ? <span className="tv-meta">{formatDate(locale, view.date)}</span> : null}
        </div>
        <div className="tv-head-side">
          {view ? (
            <span className="tv-updated tabular">
              {t("liveFloor.updatedAt")}: <strong>{formatDateTime(locale, view.updatedAt)}</strong>
            </span>
          ) : null}
          <label className="check">
            <input type="checkbox" checked={auto} onChange={(e) => setAuto(e.target.checked)} />
            {t("liveChips.auto", { seconds: LIVE_REFRESH_MS / 1000 })}
          </label>
          <Button size="small" icon="refresh" onClick={bump}>{t("common.refresh")}</Button>
          <Button size="small" onClick={() => void boardRef.current?.requestFullscreen?.()}>{t("liveFloor.fullscreen")}</Button>
        </div>
      </header>
      {stale ? (
        <div className="tv-stale" role="alert">
          <Icon name="warning" size={20} />
          {view ? t("liveFloor.stale", { seconds: formatInteger(locale, view.ageSeconds) }) : t("liveFloor.staleNoData")}
        </div>
      ) : null}
      <ProblemAlert error={live.error} />
      {view ? <Board view={view} page={page} onPage={setPage} /> : <p className="tv-note">{t("app.loading")}</p>}
    </div>
  );
}

export function LiveFloorPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <LiveFloorContent />
    </ScreenGuard>
  );
}
