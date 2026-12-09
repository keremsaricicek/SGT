"use client";

import { useState } from "react";
import type { ReactNode } from "react";
import { Can } from "@/shared/access/AccessProvider";
import { useCurrentUserId } from "@/shared/auth/useCurrentUserId";
import { formatDateTime } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { label } from "@/shared/i18n/dynamicLabel";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { Dialog } from "@/shared/ui/Dialog";
import { Section } from "@/shared/ui/layout";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { canDecideClose, createSurveillanceService } from "../api/surveillanceService";
import type { IncidentNote, IncidentReport, IncidentTimeline } from "../api/surveillanceService";
import { SCREEN_INCIDENTS } from "../screens";
import { CloseDecisionForm, CloseRequestForm, NoteForm } from "./IncidentForms";

type Active = "note" | "close" | "decide" | "report" | null;

function Fact({ term, children }: { term: string; children: ReactNode }) {
  return (
    <div>
      <dt>{term}</dt>
      <dd>{children}</dd>
    </div>
  );
}

/** Olay raporu: yazdırılabilir görünüm (yalnız okuma). */
function ReportView({ report }: { report: IncidentReport }) {
  const { t, locale } = useI18n();
  const dash = t("surv.report.none");
  return (
    <div className="print-area">
      <dl className="facts">
        <Fact term={t("surv.field.title")}>{report.title}</Fact>
        <Fact term={t("surv.field.category")}>{label(t, `surv.category.${report.category}`)}</Fact>
        <Fact term={t("surv.field.severity")}>{label(t, `surv.severity.${report.severity}`)}</Fact>
        <Fact term={t("surv.field.location")}>{report.location}</Fact>
        <Fact term={t("surv.field.occurredAt")}>{formatDateTime(locale, report.occurredAt)}</Fact>
        <Fact term={t("surv.detail.openedAt")}>{formatDateTime(locale, report.openedAt)}</Fact>
        <Fact term={t("surv.field.camera")}>{report.cameraRef ?? dash}</Fact>
        <Fact term={t("surv.field.player")}>{report.playerNumber ?? dash}</Fact>
        <Fact term={t("common.status")}>{label(t, `status.${report.status}`)}</Fact>
        <Fact term={t("surv.detail.closedAt")}>{report.closedAt ? formatDateTime(locale, report.closedAt) : dash}</Fact>
        <Fact term={t("surv.field.description")}>{report.description}</Fact>
        <Fact term={t("surv.field.resolution")}>{report.resolution ?? dash}</Fact>
      </dl>
      <DataGrid<IncidentNote>
        label={t("surv.detail.notes")}
        density="compact"
        rows={report.notes}
        rowKey={(n) => n.id}
        columns={[
          { key: "at", header: t("common.time"), cell: (n) => formatDateTime(locale, n.at) },
          { key: "text", header: t("surv.field.note"), className: "wrap", cell: (n) => n.text },
          { key: "reason", header: t("common.reasonCode"), cell: (n) => <code>{n.reasonCode}</code> },
        ]}
      />
    </div>
  );
}

/** Seçili olayın ayrıntısı, notları, geçmişi ve (yetkiye göre) işlemleri. Her işlem kendi penceresinde açılır. */
export function IncidentDetail({ id, version, onChanged }: { id: string; version: number; onChanged: () => void }) {
  const { t, locale } = useI18n();
  const me = useCurrentUserId();
  const [active, setActive] = useState<Active>(null);
  const query = useApiQuery(`surveillance/incident/${id}#${version}`, (api) => createSurveillanceService(api).report(id));
  const report = query.data;

  if (!report) {
    return (
      <Section title={t("surv.detail.title")}>
        <ProblemAlert error={query.error} />
        {query.loading ? <p className="muted">{t("app.loading")}</p> : null}
      </Section>
    );
  }

  const isOpen = report.status === "Open";
  const isClosed = report.status === "Closed";
  const awaitingDecision = report.status === "ClosePending";
  const requestedByMe = me !== null && report.closeRequestedBy === me;
  const decidable = canDecideClose(report, me);
  const done = () => {
    setActive(null);
    onChanged();
  };

  return (
    <>
      <Section
        title={report.title}
        aside={<StatusBadge status={report.status} />}
      >
        <ProblemAlert error={query.error} />
        <dl className="facts">
          <Fact term={t("surv.field.category")}>{label(t, `surv.category.${report.category}`)}</Fact>
          <Fact term={t("surv.field.severity")}>{label(t, `surv.severity.${report.severity}`)}</Fact>
          <Fact term={t("surv.field.location")}>{report.location}</Fact>
          <Fact term={t("surv.field.occurredAt")}>{formatDateTime(locale, report.occurredAt)}</Fact>
          <Fact term={t("surv.detail.openedAt")}>{formatDateTime(locale, report.openedAt)}</Fact>
          <Fact term={t("surv.field.description")}>{report.description}</Fact>
          {report.resolution ? <Fact term={t("surv.field.resolution")}>{report.resolution}</Fact> : null}
        </dl>
        {isClosed ? <p className="notice">{t("surv.detail.closed")}</p> : null}
        {awaitingDecision ? (
          <p className="info-note">{requestedByMe ? t("surv.detail.closeRequestedByYou") : t("surv.detail.closeRequested")}</p>
        ) : null}
        <div className="row-actions">
          {!isClosed ? (
            <Can screen={SCREEN_INCIDENTS} action="note">
              <Button size="small" icon="document" onClick={() => setActive("note")}>{t("surv.action.note")}</Button>
            </Can>
          ) : null}
          {isOpen ? (
            <Can screen={SCREEN_INCIDENTS} action="close">
              <Button size="small" icon="lock" onClick={() => setActive("close")}>{t("surv.action.requestClose")}</Button>
            </Can>
          ) : null}
          {decidable ? (
            <Can screen={SCREEN_INCIDENTS} action="approve_close">
              <Button size="small" variant="primary" onClick={() => setActive("decide")}>{t("surv.action.decide")}</Button>
            </Can>
          ) : null}
          <Button size="small" icon="report" onClick={() => setActive("report")}>{t("surv.action.report")}</Button>
        </div>
      </Section>

      <Section title={t("surv.detail.notes")} flush>
        <DataGrid<IncidentNote>
          label={t("surv.detail.notes")}
          density="compact"
          rows={report.notes}
          rowKey={(n) => n.id}
          columns={[
            { key: "at", header: t("common.time"), cell: (n) => formatDateTime(locale, n.at) },
            { key: "text", header: t("surv.field.note"), className: "wrap", cell: (n) => n.text },
            { key: "reason", header: t("common.reasonCode"), cell: (n) => <code>{n.reasonCode}</code> },
          ]}
        />
      </Section>

      <Section title={t("surv.detail.timeline")} flush>
        <DataGrid<IncidentTimeline>
          label={t("surv.detail.timeline")}
          density="compact"
          rows={report.timeline}
          rowKey={(e) => `${e.at}|${e.kind}|${e.correlationId}`}
          columns={[
            { key: "at", header: t("common.time"), cell: (e) => formatDateTime(locale, e.at) },
            { key: "kind", header: t("common.kind"), cell: (e) => <Badge>{label(t, `surv.event.${e.kind}`)}</Badge> },
            { key: "text", header: t("surv.field.note"), className: "wrap", cell: (e) => e.text ?? "" },
            { key: "reason", header: t("common.reasonCode"), cell: (e) => <code>{e.reasonCode}</code> },
          ]}
        />
      </Section>

      <OperationDialog open={active === "note"} title={t("surv.action.note")} onClose={() => setActive(null)}>
        <NoteForm incidentId={id} onCancel={() => setActive(null)} onDone={done} />
      </OperationDialog>
      <OperationDialog open={active === "close"} title={t("surv.action.requestClose")} onClose={() => setActive(null)}>
        <CloseRequestForm incidentId={id} onCancel={() => setActive(null)} onDone={done} />
      </OperationDialog>
      <OperationDialog open={active === "decide"} title={t("surv.action.decide")} onClose={() => setActive(null)}>
        <CloseDecisionForm incidentId={id} onCancel={() => setActive(null)} onDone={done} />
      </OperationDialog>
      <Dialog open={active === "report"} title={t("surv.report.title")} onClose={() => setActive(null)}>
        <div className="row-actions">
          <Button size="small" icon="report" onClick={() => window.print()}>{t("surv.report.print")}</Button>
        </div>
        <ReportView report={report} />
      </Dialog>
    </>
  );
}
