"use client";

import { useState } from "react";
import { ShiftSelectField } from "@/shared/cage/ShiftSelectField";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useMyShift } from "@/shared/cage/useMyShift";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { PromoCashMovement } from "../api/promoCashService";
import { PROMO_CASH_KINDS, PROMO_CASH_STATUSES, createPromoCashService } from "../api/promoCashService";
import { usePromoCash } from "../hooks/usePromoCash";

const SCREEN = "cage.promo_cash";
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function ApplyForm({ movement, defaultShiftId, onCancel, onDone }: { movement: PromoCashMovement; defaultShiftId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [shiftId, setShiftId] = useState(defaultShiftId);
  return (
    <OperationForm
      submitLabel={t("promoCash.apply")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (GUID.test(shiftId.trim()) ? (api) => createPromoCashService(api).apply(movement.id, shiftId.trim(), reasonCode) : null)}
    >
      <p className="span-all">
        {t(`promoCash.kind.${movement.kind as "EntryFee"}`)} · {movement.currency} <Amount value={movement.amount} />
      </p>
      <p className="info-note span-all">{t(movement.kind === "EntryFee" || movement.kind === "FreePlay" ? "promoCash.hintIn" : "promoCash.hintOut")}</p>
      <ShiftSelectField value={shiftId} onChange={setShiftId} />
    </OperationForm>
  );
}

function PromoCashContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [status, setStatus] = useState("Pending");
  const [kind, setKind] = useState("");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<PromoCashMovement | null>(null);
  const list = usePromoCash(status, kind, token);
  const mine = useMyShift();
  const close = () => setActive(null);
  return (
    <Page
      title={t("promoCash.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={<Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={list.error ?? mine.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {PROMO_CASH_STATUSES.map((s) => (
              <option key={s} value={s}>
                {t(`status.${s}`)}
              </option>
            ))}
          </SelectField>
          <SelectField label={t("common.kind")} value={kind} onChange={(e) => setKind(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {PROMO_CASH_KINDS.map((k) => (
              <option key={k} value={k}>
                {t(`promoCash.kind.${k}`)}
              </option>
            ))}
          </SelectField>
        </div>
        <DataGrid<PromoCashMovement>
          label={t("promoCash.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(m) => m.id}
          columns={[
            { key: "kind", header: t("common.kind"), cell: (m) => t(`promoCash.kind.${m.kind as "EntryFee"}`) },
            { key: "player", header: t("common.player"), cell: (m) => <code>{m.playerId.slice(0, 8)}</code> },
            { key: "amount", header: t("common.amount"), align: "end", cell: (m) => <><span className="muted">{m.currency}</span> <Amount value={m.amount} /></> },
            { key: "try", header: t("promoCash.tryAmount"), align: "end", cell: (m) => (m.tryAmount == null ? "—" : <Amount value={m.tryAmount} />) },
            { key: "status", header: t("common.status"), cell: (m) => <StatusBadge status={m.status} /> },
            { key: "error", header: t("promoCash.errorCode"), cell: (m) => m.errorCode ?? "—" },
            { key: "occurred", header: t("promoCash.occurredAt"), cell: (m) => formatDateTime(locale, m.occurredAt) },
            { key: "resolved", header: t("promoCash.resolvedAt"), cell: (m) => formatDateTime(locale, m.resolvedAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (m) => (m.status === "Pending" && policy.can(SCREEN, "apply") ? <Button size="small" onClick={() => setActive(m)}>{t("promoCash.apply")}</Button> : null),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={t("promoCash.apply")} onClose={close}>
        {active ? (
          <ApplyForm
            movement={active}
            defaultShiftId={mine.shiftId ?? ""}
            onCancel={close}
            onDone={() => {
              close();
              setToken((n) => n + 1);
            }}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function PromoCashPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <PromoCashContent />
    </ScreenGuard>
  );
}
