"use client";

import type { ReactNode } from "react";
import { todayLocal } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { TextField } from "@/shared/ui/form";

/** Ayın ilk günü (YYYY-MM-01) — rapor dönemi başlangıcı varsayılanı. */
export function monthStart(date: string): string {
  return `${date.slice(0, 7)}-01`;
}

export function defaultPeriod(now: Date = new Date()): { from: string; to: string } {
  const to = todayLocal(now);
  return { from: monthStart(to), to };
}

/** Rapor dönemi geçerli mi: iki tarih de dolu ve başlangıç bitişten büyük değil (YYYY-MM-DD metin karşılaştırması tarih sırasıdır). */
export function validRange(from: string, to: string): boolean {
  return Boolean(from) && Boolean(to) && from <= to;
}

export function PeriodFilter({ from, to, onFrom, onTo }: { from: string; to: string; onFrom: (v: string) => void; onTo: (v: string) => void }) {
  const { t } = useI18n();
  return (
    <>
      <TextField label={t("common.from")} type="date" value={from} onChange={(e) => onFrom(e.target.value)} required />
      <TextField label={t("common.to")} type="date" value={to} onChange={(e) => onTo(e.target.value)} required />
    </>
  );
}

/** Denge göstergesi: renk + metin (yalnızca renge dayanmaz). */
export function BalanceBadge({ balanced }: { balanced: boolean }) {
  const { t } = useI18n();
  return <Badge tone={balanced ? "success" : "danger"}>{balanced ? t("acc.balanced") : t("acc.unbalanced")}</Badge>;
}

export function Figure({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="figure">
      <span>{label}</span>
      <strong>{children}</strong>
    </div>
  );
}
