"use client";

import { useState } from "react";
import type { FormEvent } from "react";
import { formatDateTime, localInputToIso } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { TextField } from "@/shared/ui/form";
import { LoadMore } from "@/shared/ui/LoadMore";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { PlayerHistoryEntry, RestrictionHistory } from "../api/types";
import { Badge } from "@/shared/ui/Badge";
import { usePlayerHistory, useRestrictionHistory } from "../hooks/usePlayerHistory";

function isoDaysAgo(days: number): string {
  return new Date(Date.now() - days * 86_400_000).toISOString();
}

/** Ziyaret/oyun/kasa olayları (Spec 020); varsayılan son 30 gün. */
export function PlayerHistoryTab({ playerId }: { playerId: string }) {
  const { t, locale } = useI18n();
  const [range, setRange] = useState(() => ({ from: isoDaysAgo(30), to: new Date(Date.now() + 86_400_000).toISOString() }));
  const [form, setForm] = useState({ from: "", to: "" });
  const list = usePlayerHistory(playerId, range.from, range.to);
  const submit = (event: FormEvent) => {
    event.preventDefault();
    setRange({ from: localInputToIso(form.from) ?? isoDaysAgo(30), to: localInputToIso(form.to) ?? new Date(Date.now() + 86_400_000).toISOString() });
  };
  return (
    <>
      <form className="grid-filter" onSubmit={submit}>
        <TextField label={t("common.from")} type="datetime-local" value={form.from} onChange={(e) => setForm((f) => ({ ...f, from: e.target.value }))} />
        <TextField label={t("common.to")} type="datetime-local" value={form.to} onChange={(e) => setForm((f) => ({ ...f, to: e.target.value }))} />
        <Button type="submit" icon="filter">{t("common.filter")}</Button>
      </form>
      <ProblemAlert error={list.error} />
      <DataGrid<PlayerHistoryEntry>
        label={t("players.history.title")}
        rows={list.items}
        loading={list.loading}
        rowKey={(e) => e.id}
        columns={[
          { key: "at", header: t("common.time"), cell: (e) => formatDateTime(locale, e.occurredAt) },
          { key: "kind", header: t("common.kind"), cell: (e) => e.kind },
          { key: "detail", header: t("common.details"), className: "wrap", cell: (e) => e.detail },
          { key: "terminal", header: t("common.terminal"), cell: (e) => e.terminal },
          { key: "reason", header: t("common.reasonCode"), cell: (e) => <code>{e.reasonCode}</code> },
        ]}
      />
      <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
    </>
  );
}

/** Kaldırılanlar dahil kısıtlama geçmişi (Spec 024). */
export function RestrictionHistoryTab({ playerId }: { playerId: string }) {
  const { t, locale } = useI18n();
  const history = useRestrictionHistory(playerId);
  return (
    <>
      <ProblemAlert error={history.error} />
      <DataGrid<RestrictionHistory>
        label={t("players.restrictionHistory")}
        rows={history.data}
        loading={history.loading}
        rowClassName={(r) => (r.isActive ? "restricted" : undefined)}
        rowKey={(r) => r.id}
        columns={[
          { key: "type", header: t("players.restrictions.type"), cell: (r) => t(`players.restrictionType.${r.type as "Banned"}`) },
          { key: "state", header: t("common.status"), cell: (r) => <Badge tone={r.isActive ? "restricted" : "neutral"}>{r.isActive ? t("players.restrictions.active") : t("players.restrictions.removed")}</Badge> },
          { key: "note", header: t("players.restrictions.note"), className: "wrap", cell: (r) => r.note ?? "—" },
          { key: "until", header: t("players.restrictions.until"), cell: (r) => formatDateTime(locale, r.until) },
          { key: "added", header: t("players.restrictions.addedAt"), cell: (r) => formatDateTime(locale, r.addedAt) },
          { key: "removed", header: t("players.restrictions.removedAt"), cell: (r) => formatDateTime(locale, r.removedAt) },
        ]}
      />
    </>
  );
}
