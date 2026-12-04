"use client";

import Link from "next/link";
import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { CURRENCIES } from "@/shared/format/decimal";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PlayerLookupField } from "@/shared/lookup/PlayerLookupField";
import { routes } from "@/shared/navigation/routes";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createFbService } from "../api/fbService";
import type { Outlet, TabSummary } from "../api/types";
import { TAB_STATUSES } from "../api/types";
import { useOutlets, useTabs } from "../hooks/useFb";
import { SCREEN_TABS } from "./screens";

function OpenTabForm({ outlets, onCancel, onDone }: { outlets: readonly Outlet[]; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [outletId, setOutletId] = useState(outlets[0]?.id ?? "");
  const [place, setPlace] = useState("");
  const [currency, setCurrency] = useState("TRY");
  const [playerId, setPlayerId] = useState("");
  const tabId = useRequestId(JSON.stringify([outletId, place, currency, playerId]));
  return (
    <OperationForm
      submitLabel={t("fb.tabs.open")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        outletId && place.trim()
          ? (api) => createFbService(api).openTab({ tabId, outletId, place: place.trim(), currency, playerId: playerId || null, reasonCode })
          : null
      }
    >
      <SelectField label={t("fb.tabs.outlet")} value={outletId} onChange={(e) => setOutletId(e.target.value)} required>
        {outlets.map((o) => (
          <option key={o.id} value={o.id}>
            {o.code} · {o.name}
          </option>
        ))}
      </SelectField>
      <TextField label={t("fb.tabs.place")} value={place} onChange={(e) => setPlace(e.target.value)} required placeholder={t("fb.tabs.placeHint")} />
      <SelectField label={t("common.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)} required>
        {CURRENCIES.map((c) => (
          <option key={c}>{c}</option>
        ))}
      </SelectField>
      <PlayerLookupField value={playerId} onChange={setPlayerId} label={`${t("common.player")} (${t("common.optional")})`} />
    </OperationForm>
  );
}

function TabsContent() {
  const { t, locale } = useI18n();
  const outlets = useOutlets();
  const [outletId, setOutletId] = useState("");
  const [status, setStatus] = useState("Open");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useTabs(outletId, status, token);
  const outletName = (id: string) => outlets.data?.find((o) => o.id === id)?.name ?? id.slice(0, 8);
  return (
    <Page
      title={t("fb.tabs.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_TABS} action="open">
            <Button icon="add" onClick={() => setOpen(true)} disabled={!outlets.data?.length}>{t("fb.tabs.open")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? outlets.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("fb.tabs.outlet")} value={outletId} onChange={(e) => setOutletId(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {(outlets.data ?? []).map((o) => (
              <option key={o.id} value={o.id}>
                {o.name}
              </option>
            ))}
          </SelectField>
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {TAB_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<TabSummary>
          label={t("fb.tabs.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "place", header: t("fb.tabs.place"), cell: (x) => x.place },
            { key: "outlet", header: t("fb.tabs.outlet"), cell: (x) => outletName(x.outletId) },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            { key: "opened", header: t("fb.tabs.openedAt"), cell: (x) => formatDateTime(locale, x.openedAt) },
            { key: "total", header: t("common.total"), align: "end", cell: (x) => <><span className="muted">{x.currency}</span> <Amount value={x.total} /></> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => <Link className="btn small" href={routes.fbTab(x.id)}>{t("common.details")}</Link>,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("fb.tabs.open")} onClose={() => setOpen(false)}>
        <OpenTabForm
          outlets={outlets.data ?? []}
          onCancel={() => setOpen(false)}
          onDone={() => {
            setOpen(false);
            setToken((n) => n + 1);
          }}
        />
      </OperationDialog>
    </Page>
  );
}

export function TabsPage() {
  return (
    <ScreenGuard screen={SCREEN_TABS}>
      <TabsContent />
    </ScreenGuard>
  );
}
