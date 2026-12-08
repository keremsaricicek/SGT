"use client";

import { useState } from "react";
import { ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n, useT } from "@/shared/i18n/I18nProvider";
import { PlayerLookupField } from "@/shared/lookup/PlayerLookupField";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createDealerService } from "../api/dealerService";
import type { FloorLocation } from "../api/dealerService";
import { useFloorTables } from "../hooks/useFloor";

const SCREEN = "player.locator";

function LocationContent() {
  const t = useT();
  const { locale } = useI18n();
  const tables = useFloorTables();
  const [tableId, setTableId] = useState("");
  const [token, setToken] = useState(0);
  const [playerId, setPlayerId] = useState("");
  const locations = useApiQuery(`floor/locations?${tableId}#${token}`, (api) => createDealerService(api).locations(tableId || null));
  const where = useApiQuery(playerId ? `floor/players/${playerId}/location#${token}` : null, (api) => createDealerService(api).playerLocation(playerId));
  const tableCodes = new Map((tables.data ?? []).map((tb) => [tb.tableId, tb.code]));

  return (
    <Page
      title={t("locator.title")}
      meta={locations.data ? t("common.records", { count: locations.data.length }) : null}
      actions={<Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={locations.error ?? where.error} />
      <Section title={t("locator.find")}>
        <PlayerLookupField value={playerId} onChange={setPlayerId} />
        {playerId ? (
          where.data ? (
            <p className="info-note">
              {t("locator.at")}: <code>{where.data.tableCode}</code> · {formatDateTime(locale, where.data.since)}
            </p>
          ) : where.loading ? null : (
            <p className="muted">{t("locator.none")}</p>
          )
        ) : null}
      </Section>
      <Section title={t("locator.onFloor")} flush>
        <div className="grid-filter">
          <SelectField label={t("dealer.table")} value={tableId} onChange={(e) => setTableId(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {(tables.data ?? []).map((tb) => (
              <option key={tb.tableId} value={tb.tableId}>
                {tb.code}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<FloorLocation>
          label={t("locator.onFloor")}
          rows={locations.data}
          loading={locations.loading}
          rowKey={(l) => `${l.playerId}-${l.tableId}`}
          columns={[
            { key: "table", header: t("dealer.table"), cell: (l) => <code>{tableCodes.get(l.tableId) ?? l.tableCode}</code> },
            { key: "seat", header: t("locator.seat"), align: "end", cell: (l) => l.seat ?? "—" },
            { key: "number", header: t("locator.playerNumber"), cell: (l) => l.playerNumber ?? "—" },
            { key: "since", header: t("locator.since"), cell: (l) => formatDateTime(locale, l.since) },
          ]}
        />
      </Section>
    </Page>
  );
}

export function PlayerLocationPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <LocationContent />
    </ScreenGuard>
  );
}
