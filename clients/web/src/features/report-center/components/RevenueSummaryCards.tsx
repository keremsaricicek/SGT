"use client";

import { formatAmount, formatInteger } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { ColumnRef } from "./revenueSummary";
import { summarizePickup, summarizeRevenueMgmt } from "./revenueSummary";

interface Card {
  readonly label: string;
  readonly value: string;
}

function Cards({ currency, cards }: { currency: string; cards: readonly Card[] }) {
  return (
    <div className="kpi-group">
      <h3 className="kpi-title">{currency}</h3>
      <div className="kpi-grid">
        {cards.map((card) => (
          <div className="kpi" key={card.label}>
            <span className="kpi-label">{card.label}</span>
            <span className="kpi-value tabular">{card.value}</span>
          </div>
        ))}
      </div>
    </div>
  );
}

/** Özet kartları (tablo yerine sayılar): seçilen dönemin tüm satırlarından, para birimi başına. */
export function RevenueSummaryCards({
  code,
  columns,
  rows,
}: {
  code: "hotel-revenue-mgmt" | "hotel-pickup";
  columns: readonly ColumnRef[];
  rows: readonly (readonly string[])[];
}) {
  const { t, locale } = useI18n();
  const dash = "—";
  const money = (value: number | null, currency: string) => (value === null ? dash : formatAmount(locale, value, currency));
  const percent = (value: number | null) => (value === null ? dash : `${formatInteger(locale, value)} %`);

  if (code === "hotel-pickup") {
    const groups = summarizePickup(columns, rows);
    if (groups.length === 0) return <p className="muted">{t("rev.empty")}</p>;
    return (
      <section className="summary-block" aria-label={t("rev.summary")}>
        <h2 className="section-title">{t("rev.summary")}</h2>
        <p className="muted">{t("rev.summary.hint")}</p>
        {groups.map((g) => (
          <Cards
            key={g.currency}
            currency={g.currency}
            cards={[
              { label: t("rev.reservations"), value: formatInteger(locale, g.reservations) },
              { label: t("rev.roomNights"), value: formatInteger(locale, g.roomNights) },
              { label: t("rev.revenue"), value: formatAmount(locale, g.revenue, g.currency) },
              { label: t("rev.avgRate"), value: money(g.avgRate, g.currency) },
            ]}
          />
        ))}
      </section>
    );
  }

  const groups = summarizeRevenueMgmt(columns, rows);
  if (groups.length === 0) return <p className="muted">{t("rev.empty")}</p>;
  return (
    <section className="summary-block" aria-label={t("rev.summary")}>
      <h2 className="section-title">{t("rev.summary")}</h2>
      <p className="muted">{t("rev.summary.hint")}</p>
      {groups.map((g) => (
        <Cards
          key={g.currency}
          currency={g.currency}
          cards={[
            { label: t("rev.rooms"), value: formatInteger(locale, g.rooms) },
            { label: t("rev.occupied"), value: formatInteger(locale, g.occupied) },
            { label: t("rev.occupancy"), value: percent(g.occupancy) },
            { label: t("rev.roomRevenue"), value: formatAmount(locale, g.roomRevenue, g.currency) },
            { label: t("rev.adr"), value: money(g.adr, g.currency) },
            { label: t("rev.revpar"), value: money(g.revpar, g.currency) },
          ]}
        />
      ))}
    </section>
  );
}
