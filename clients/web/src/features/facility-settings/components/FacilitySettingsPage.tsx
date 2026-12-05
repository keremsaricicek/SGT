"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { SettingProposal, SettingView } from "../api/facilitySettingsService";
import { PROPOSAL_STATUSES, createFacilitySettingsService, parseSettingDocument } from "../api/facilitySettingsService";
import { useCurrentSettings, useSettingProposals } from "../hooks/useFacilitySettings";

const SCREEN = "settings.finance";

function pretty(document: string): string {
  try {
    return JSON.stringify(JSON.parse(document), null, 2);
  } catch {
    return document;
  }
}

function ProposeForm({ settings, onCancel, onDone }: { settings: readonly SettingView[]; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [scope, setScope] = useState(settings[0]?.scope ?? "");
  const [text, setText] = useState(settings[0] ? pretty(settings[0].document) : "{}");
  const [note, setNote] = useState("");
  const requestId = useRequestId(JSON.stringify([scope, text, note]));
  const pick = (value: string) => {
    setScope(value);
    const found = settings.find((s) => s.scope === value);
    if (found) setText(pretty(found.document));
  };
  return (
    <OperationForm
      submitLabel={t("settings.propose")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const document = parseSettingDocument(text);
        if (!document || !scope) return null;
        return (api) => createFacilitySettingsService(api).propose({ requestId, scope, document, note: note.trim() || null, reasonCode });
      }}
    >
      <SelectField label={t("settings.scope")} value={scope} onChange={(e) => pick(e.target.value)} required>
        {settings.map((s) => (
          <option key={s.scope} value={s.scope}>
            {s.scope}
          </option>
        ))}
      </SelectField>
      <label className="field is-required span-all">
        <span>{t("settings.document")}</span>
        <textarea className="mono" rows={12} value={text} onChange={(e) => setText(e.target.value)} spellCheck={false} />
      </label>
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} className="span-all" />
    </OperationForm>
  );
}

function SettingsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("");
  const [token, setToken] = useState(0);
  const [proposing, setProposing] = useState(false);
  const [deciding, setDeciding] = useState<SettingProposal | null>(null);
  const current = useCurrentSettings();
  const proposals = useSettingProposals(status, token);
  const refresh = () => {
    current.reload();
    setToken((n) => n + 1);
  };

  return (
    <Page
      title={t("settings.title")}
      meta={t("settings.fourEyes")}
      actions={
        <>
          <Can screen={SCREEN} action="propose">
            <Button icon="add" onClick={() => setProposing(true)} disabled={!current.data}>
              {t("settings.propose")}
            </Button>
          </Can>
          <Button icon="refresh" onClick={refresh}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={current.error ?? proposals.error} />
      <Section title={t("settings.current")} flush>
        <DataGrid<SettingView>
          label={t("settings.current")}
          rows={current.data?.items}
          loading={current.loading}
          rowKey={(s) => s.scope}
          columns={[
            { key: "scope", header: t("settings.scope"), cell: (s) => <strong>{s.scope}</strong> },
            { key: "version", header: t("settings.version"), align: "end", cell: (s) => s.version },
            { key: "default", header: t("common.status"), cell: (s) => (s.isDefault ? <Badge>{t("settings.default")}</Badge> : <Badge tone="success">{t("settings.approved")}</Badge>) },
            { key: "approvedAt", header: t("settings.approvedAt"), cell: (s) => formatDateTime(locale, s.approvedAt) },
            {
              key: "document",
              header: t("settings.document"),
              className: "wrap",
              cell: (s) => (
                <details>
                  <summary>{t("common.details")}</summary>
                  <pre className="mono">{pretty(s.document)}</pre>
                </details>
              ),
            },
          ]}
        />
      </Section>
      <Section title={t("settings.proposals")} aside={proposals.items ? t("common.records", { count: proposals.items.length }) : null} flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {PROPOSAL_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<SettingProposal>
          label={t("settings.proposals")}
          rows={proposals.items}
          loading={proposals.loading}
          rowKey={(p) => p.id}
          columns={[
            { key: "scope", header: t("settings.scope"), cell: (p) => p.scope },
            { key: "base", header: t("settings.baseVersion"), align: "end", cell: (p) => p.baseVersion },
            { key: "status", header: t("common.status"), cell: (p) => <StatusBadge status={p.status} /> },
            { key: "note", header: t("common.note"), className: "wrap", cell: (p) => p.note || "—" },
            { key: "at", header: t("common.requestedAt"), cell: (p) => formatDateTime(locale, p.requestedAt) },
            { key: "result", header: t("settings.resultVersion"), align: "end", cell: (p) => p.resultVersion ?? "—" },
            {
              key: "document",
              header: t("settings.document"),
              className: "wrap",
              cell: (p) => (
                <details>
                  <summary>{t("common.details")}</summary>
                  <pre className="mono">{pretty(p.document)}</pre>
                </details>
              ),
            },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.decision")}</span>,
              className: "actions",
              cell: (p) =>
                p.status === "Pending" && policy.can(SCREEN, "approve") ? (
                  <Button size="small" onClick={() => setDeciding(p)}>{t("common.decide")}</Button>
                ) : null,
            },
          ]}
        />
        <LoadMore show={proposals.hasMore} pending={proposals.loadingMore} onClick={() => void proposals.loadMore()} />
      </Section>
      <OperationDialog open={proposing} title={t("settings.propose")} onClose={() => setProposing(false)}>
        {proposing && current.data ? (
          <ProposeForm
            settings={current.data.items}
            onCancel={() => setProposing(false)}
            onDone={() => {
              setProposing(false);
              refresh();
            }}
          />
        ) : null}
      </OperationDialog>
      <OperationDialog open={deciding !== null} title={t("common.decision")} onClose={() => setDeciding(null)}>
        {deciding ? (
          <DecisionForm
            onCancel={() => setDeciding(null)}
            onDone={() => {
              setDeciding(null);
              refresh();
            }}
            decide={(approve, reasonCode) => (api) => createFacilitySettingsService(api).decide(deciding.id, approve, reasonCode)}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function FacilitySettingsPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <SettingsContent />
    </ScreenGuard>
  );
}
