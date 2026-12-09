"use client";

import { useCallback, useState } from "react";
import { useRouter } from "next/navigation";
import type { SgtApi } from "@/shared/api/client";
import { ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/tr";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { APPROVAL_MODULES, createApprovalsService } from "@/shared/approvals/approvalsService";
import type { ApprovalInboxItem } from "@/shared/approvals/approvalsService";
import { decisionHref, decisionTarget, safeSummary } from "../api/decisionTargets";
import { SCREEN_APPROVALS } from "../screens";

const MODULE_KEY: Readonly<Record<string, MessageKey>> = {
  Finance: "approvals.module.Finance",
  Slot: "approvals.module.Slot",
};

function InboxContent() {
  const { t, locale } = useI18n();
  const router = useRouter();
  const [module, setModule] = useState("");
  const [unavailable, setUnavailable] = useState<readonly string[]>([]);
  const moduleLabel = (code: string) => (MODULE_KEY[code] ? t(MODULE_KEY[code]) : code);

  const fetchPage = useCallback(
    async (api: SgtApi, cursor: string | null) => {
      const page = await createApprovalsService(api).page(module || null, cursor);
      if (cursor === null) setUnavailable(page.unavailableModules);
      return page;
    },
    [module],
  );
  const list = useCursorList<ApprovalInboxItem>(`approvals/pending#${module}`, fetchPage);

  return (
    <Page
      title={t("approvals.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={<Button icon="refresh" onClick={() => list.reload()}>{t("common.refresh")}</Button>}
    >
      <p className="hint">{t("approvals.hint")}</p>
      <ProblemAlert error={list.error} />
      {unavailable.length > 0 ? <p className="notice">{t("approvals.unavailable", { modules: unavailable.join(", ") })}</p> : null}
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("approvals.col.module")} value={module} onChange={(e) => setModule(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {APPROVAL_MODULES.map((m) => (
              <option key={m} value={m}>
                {moduleLabel(m)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<ApprovalInboxItem>
          label={t("approvals.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(i) => `${i.module}-${i.id}`}
          columns={[
            { key: "module", header: t("approvals.col.module"), cell: (i) => moduleLabel(i.module) },
            {
              key: "kind",
              header: t("common.kind"),
              cell: (i) => {
                const kind = decisionTarget(i.decisionPath).kind;
                return kind ? t(kind) : i.kind;
              },
            },
            { key: "summary", header: t("approvals.col.summary"), cell: (i) => safeSummary(i.summary) },
            {
              key: "amount",
              header: t("common.amount"),
              align: "end",
              cell: (i) => (i.amount === null ? "—" : <><span className="muted">{i.currency}</span> <Amount value={i.amount} /></>),
            },
            { key: "requestedAt", header: t("common.requestedAt"), cell: (i) => formatDateTime(locale, i.requestedAt) },
            { key: "state", header: t("approvals.col.state"), cell: (i) => (i.canDecide ? null : <Badge>{t("approvals.own")}</Badge>) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (i) => {
                // Talep sahibine karar düğmesi gösterilmez (dört göz); sunucu da aynı kararı verir.
                if (!i.canDecide) return null;
                const href = decisionHref(decisionTarget(i.decisionPath), i.id);
                if (!href) return <span className="muted">{t("approvals.noScreen")}</span>;
                return (
                  <Button size="small" onClick={() => router.push(href)}>
                    {t("approvals.goDecide")}
                  </Button>
                );
              },
            },
          ]}
        />
        <div className="panel-body">
          <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
        </div>
      </Section>
    </Page>
  );
}

export function ApprovalInboxPage() {
  return (
    <ScreenGuard screen={SCREEN_APPROVALS}>
      <InboxContent />
    </ScreenGuard>
  );
}
