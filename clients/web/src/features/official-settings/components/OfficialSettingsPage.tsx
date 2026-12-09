"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useCurrentUserId } from "@/shared/auth/useCurrentUserId";
import { formatAmount, formatDateTime } from "@/shared/format/format";
import { newRequestId } from "@/shared/format/decimal";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { Locale } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { createOfficialSettingsService, OFFICIAL_CURRENCIES, parseTaxPercent, parseThreshold } from "../api/officialSettingsService";
import type { OfficialProposal, OfficialSettings } from "../api/officialSettingsService";

const SCREEN = "report.official_settings";

/** Eşik sözlüğünü para birimi sırasıyla metne çevirir: "TRY 5.000,00 · USD —". */
function thresholdsText(locale: Locale, thresholds: Record<string, string | number>, none: string): string {
  const parts = OFFICIAL_CURRENCIES.filter((c) => thresholds[c] !== undefined).map((c) => formatAmount(locale, thresholds[c] ?? 0, c));
  return parts.length ? parts.join(" · ") : none;
}

function ProposeForm({ current, onCancel, onDone }: { current: OfficialSettings | undefined; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [requestId] = useState(() => newRequestId());
  const [enabled, setEnabled] = useState(current?.enabled ? "true" : "false");
  const [thresholds, setThresholds] = useState<Record<string, string>>(() =>
    Object.fromEntries(OFFICIAL_CURRENCIES.map((c) => [c, current?.thresholds[c] !== undefined ? String(current.thresholds[c]) : ""])),
  );
  const [taxPercent, setTaxPercent] = useState(current?.taxPercent != null ? String(current.taxPercent) : "");
  const [taxNumber, setTaxNumber] = useState(current?.taxNumber ?? "");

  return (
    <OperationForm
      submitLabel={t("offs.propose")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const tax = parseTaxPercent(taxPercent);
        if (taxPercent.trim() && tax === null) return null;
        const values: Record<string, string | null> = {};
        for (const c of OFFICIAL_CURRENCIES) {
          const parsed = parseThreshold(thresholds[c] ?? "");
          if (parsed === undefined) return null;
          values[c] = parsed;
        }
        return (api) =>
          createOfficialSettingsService(api).propose({
            requestId,
            enabled: enabled === "true",
            thresholds: values,
            taxPercent: tax,
            taxNumber: taxNumber.trim() || null,
            reasonCode,
          });
      }}
    >
      <p className="info-note span-all">{t("offs.hint")}</p>
      <SelectField label={t("offs.enabled")} value={enabled} onChange={(e) => setEnabled(e.target.value)} required>
        <option value="true">{t("offs.on")}</option>
        <option value="false">{t("offs.off")}</option>
      </SelectField>
      {OFFICIAL_CURRENCIES.map((c) => (
        <TextField
          key={c}
          label={t("offs.threshold", { currency: c })}
          inputMode="decimal"
          value={thresholds[c] ?? ""}
          onChange={(e) => setThresholds((prev) => ({ ...prev, [c]: e.target.value }))}
        />
      ))}
      <TextField label={t("offs.taxPercent")} inputMode="decimal" value={taxPercent} onChange={(e) => setTaxPercent(e.target.value)} />
      <TextField label={t("offs.taxNumber")} value={taxNumber} onChange={(e) => setTaxNumber(e.target.value)} />
    </OperationForm>
  );
}

function SettingsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const me = useCurrentUserId();
  const [token, setToken] = useState(0);
  const [proposing, setProposing] = useState(false);
  const [deciding, setDeciding] = useState<OfficialProposal | null>(null);
  const current = useApiQuery(`reports/official-settings#${token}`, (a) => createOfficialSettingsService(a).current());
  const list = useCursorList<OfficialProposal>(`reports/official-settings/proposals#${token}`, (a, cursor) =>
    createOfficialSettingsService(a).proposals(cursor),
  );
  const reload = () => setToken((n) => n + 1);
  const none = t("offs.thresholds.none");
  const settings = current.data;

  return (
    <Page
      title={t("offs.title")}
      actions={
        <>
          <Can screen={SCREEN} action="propose">
            <Button icon="add" variant="primary" onClick={() => setProposing(true)}>{t("offs.propose")}</Button>
          </Can>
          <Button icon="refresh" onClick={reload}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={current.error ?? list.error} />
      <Section title={t("offs.current")}>
        <p className="info-note">{t("offs.hint")}</p>
        {settings ? (
          <dl className="facts">
            <div>
              <dt>{t("offs.enabled")}</dt>
              <dd>{settings.enabled ? t("offs.on") : t("offs.off")}</dd>
            </div>
            <div>
              <dt>{t("offs.thresholds")}</dt>
              <dd>{thresholdsText(locale, settings.thresholds, none)}</dd>
            </div>
            <div>
              <dt>{t("offs.taxPercent")}</dt>
              <dd>{settings.taxPercent != null ? String(settings.taxPercent) : "—"}</dd>
            </div>
            <div>
              <dt>{t("offs.taxNumber")}</dt>
              <dd>{settings.taxNumber ?? "—"}</dd>
            </div>
          </dl>
        ) : null}
      </Section>

      <Section flush title={t("offs.proposals")}>
        <DataGrid<OfficialProposal>
          label={t("offs.proposals")}
          rows={list.items}
          loading={list.loading}
          rowKey={(p) => p.id}
          columns={[
            { key: "requested", header: t("common.requestedAt"), cell: (p) => formatDateTime(locale, p.requestedAt) },
            { key: "enabled", header: t("offs.col.enabled"), cell: (p) => (p.enabled ? t("offs.on") : t("offs.off")) },
            { key: "thresholds", header: t("offs.col.thresholds"), className: "wrap", cell: (p) => thresholdsText(locale, p.thresholds, none) },
            { key: "tax", header: t("offs.col.tax"), align: "end", cell: (p) => (p.taxPercent != null ? String(p.taxPercent) : "—") },
            { key: "status", header: t("common.status"), cell: (p) => <StatusBadge status={p.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (p) =>
                p.status === "Pending" && p.requestedBy !== me ? (
                  <Can screen={SCREEN} action="approve">
                    <Button size="small" onClick={() => setDeciding(p)}>{t("common.decide")}</Button>
                  </Can>
                ) : null,
            },
          ]}
        />
        {list.items?.length === 0 && !list.loading ? <p className="muted">{t("offs.noProposals")}</p> : null}
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
        <p className="muted">{t("offs.decideHint")}</p>
      </Section>

      <OperationDialog open={proposing} title={t("offs.propose")} onClose={() => setProposing(false)}>
        <ProposeForm
          current={settings}
          onCancel={() => setProposing(false)}
          onDone={() => {
            setProposing(false);
            reload();
          }}
        />
      </OperationDialog>
      <OperationDialog open={deciding !== null} title={t("common.decide")} onClose={() => setDeciding(null)}>
        <DecisionForm
          onCancel={() => setDeciding(null)}
          onDone={() => {
            setDeciding(null);
            reload();
          }}
          decide={(approve, reasonCode) => {
            const proposal = deciding;
            if (!proposal || !policy.can(SCREEN, "approve")) return null;
            return (a) => createOfficialSettingsService(a).decide(proposal.id, approve, reasonCode);
          }}
        />
      </OperationDialog>
    </Page>
  );
}

export function OfficialSettingsPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <SettingsContent />
    </ScreenGuard>
  );
}
