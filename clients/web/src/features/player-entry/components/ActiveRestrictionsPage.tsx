"use client";

import Link from "next/link";
import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { routes } from "@/shared/navigation/routes";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { ActiveRestriction } from "../api/playerEntryService";
import { RESTRICTION_FILTERS } from "../api/playerEntryService";
import { useActiveRestrictions } from "../hooks/usePlayerEntry";

const SCREEN = "player.restrictions";

function RestrictionsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [type, setType] = useState("");
  const [token, setToken] = useState(0);
  const list = useActiveRestrictions(type, token);
  const canOpen = policy.canView("player.profile");
  return (
    <Page
      title={t("restrictionsList.title")}
      meta={list.data ? t("common.records", { count: list.data.length }) : null}
      actions={<Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("players.restrictions.type")} value={type} onChange={(e) => setType(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {RESTRICTION_FILTERS.map((r) => (
              <option key={r} value={r}>
                {t(`players.restrictionType.${r}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<ActiveRestriction>
          label={t("restrictionsList.title")}
          rows={list.data}
          loading={list.loading}
          rowClassName={() => "restricted"}
          rowKey={(r) => r.restrictionId}
          columns={[
            { key: "number", header: t("players.number"), cell: (r) => (canOpen ? <Link href={routes.player(r.playerId)}>{r.playerNumber}</Link> : r.playerNumber) },
            { key: "name", header: t("common.player"), cell: (r) => `${r.lastName} ${r.firstName}` },
            { key: "type", header: t("players.restrictions.type"), cell: (r) => <Badge tone="restricted">{t(`players.restrictionType.${r.type as "Banned"}`)}</Badge> },
            { key: "note", header: t("players.restrictions.note"), className: "wrap", cell: (r) => r.note ?? "—" },
            { key: "until", header: t("players.restrictions.until"), cell: (r) => formatDateTime(locale, r.until) },
            { key: "added", header: t("players.restrictions.addedAt"), cell: (r) => formatDateTime(locale, r.addedAt) },
          ]}
        />
      </Section>
    </Page>
  );
}

export function ActiveRestrictionsPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <RestrictionsContent />
    </ScreenGuard>
  );
}
