"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { useApi } from "@/shared/api/ApiProvider";
import { formatDateTime } from "@/shared/format/format";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createAssistantService } from "../api/assistantService";
import type { WorkItemView } from "../api/assistantService";
import { SCREEN_WORK_ITEMS } from "./screens";

const WORK_STATUSES = ["Open", "Done"] as const;

/** Asistan iş kalemleri (ör. onaylanan durak talebinin hazırlığı). Tamamlama tek adımlık bir işlemdir. */
function CompleteButton({ item, onDone }: { item: WorkItemView; onDone: () => void }) {
  const { t } = useI18n();
  const api = useApi();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const complete = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.run((a) => createAssistantService(a).completeWorkItem(item.id));
      onDone();
    } catch (e: unknown) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };
  return (
    <span className="row-actions">
      <Button size="small" variant="primary" disabled={busy} onClick={() => void complete()}>{t("assistant.work.complete")}</Button>
      <ProblemAlert error={error} />
    </span>
  );
}

function WorkItemsContent() {
  const { t, locale } = useI18n();
  const [status, setStatus] = useState("Open");
  const [token, setToken] = useState(0);
  const list = useCursorList<WorkItemView>(`assistant/work-items?${status}#${token}`, (api, cursor) => createAssistantService(api).workItems(status, cursor));
  const reload = () => setToken((n) => n + 1);
  return (
    <Page title={t("screen.assistant.work_items")}>
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {WORK_STATUSES.map((s) => (
              <option key={s} value={s}>{t(`status.${s}`)}</option>
            ))}
          </SelectField>
        </div>
        <DataGrid<WorkItemView>
          label={t("screen.assistant.work_items")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "kind", header: t("assistant.work.kind"), cell: (x) => x.kind },
            { key: "player", header: t("assistant.stay.player"), cell: (x) => x.playerId.slice(0, 8) },
            { key: "in", header: t("assistant.work.window"), cell: (x) => `${formatDateTime(locale, x.checkIn)} - ${formatDateTime(locale, x.checkOut)}` },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) =>
                x.status === "Open" ? (
                  <Can screen={SCREEN_WORK_ITEMS} action="complete">
                    <CompleteButton item={x} onDone={reload} />
                  </Can>
                ) : null,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
    </Page>
  );
}

export function WorkItemsPage() {
  return (
    <ScreenGuard screen={SCREEN_WORK_ITEMS}>
      <WorkItemsContent />
    </ScreenGuard>
  );
}
