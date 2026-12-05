"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { LoadMore } from "@/shared/ui/LoadMore";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createAccountingService } from "../api/accountingService";
import type { Account, SeedResult } from "../api/types";
import { ACCOUNT_KINDS } from "../api/types";
import { useAccounts } from "../hooks/useAccounting";
import { SCREEN_CHART } from "./screens";

function DefineForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [kind, setKind] = useState<string>(ACCOUNT_KINDS[0]);
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (code.trim() && name.trim() ? (api) => createAccountingService(api).defineAccount({ code: code.trim(), name: name.trim(), kind, reasonCode }) : null)}
    >
      <TextField label={t("common.code")} value={code} onChange={(e) => setCode(e.target.value)} required maxLength={20} />
      <TextField label={t("common.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <SelectField label={t("common.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {ACCOUNT_KINDS.map((k) => (
          <option key={k} value={k}>
            {t(`acc.kind.${k}`)}
          </option>
        ))}
      </SelectField>
    </OperationForm>
  );
}

function DeactivateForm({ account, onCancel, onDone }: { account: Account; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  return (
    <OperationForm submitLabel={t("acc.chart.deactivate")} onCancel={onCancel} onDone={onDone} build={(reasonCode) => (api) => createAccountingService(api).deactivateAccount(account.code, reasonCode)}>
      <p className="span-all">
        {account.code} · {account.name}
      </p>
    </OperationForm>
  );
}

function SeedForm({ onCancel, onDone }: { onCancel: () => void; onDone: (result: SeedResult) => void }) {
  const { t } = useI18n();
  return (
    <OperationForm
      submitLabel={t("acc.chart.seed")}
      onCancel={onCancel}
      onDone={(result) => onDone(result as SeedResult)}
      build={(reasonCode) => (api) => createAccountingService(api).seedStandard(reasonCode)}
    >
      <p className="info-note span-all">{t("acc.chart.seedHint")}</p>
    </OperationForm>
  );
}

type Active = { readonly mode: "define" | "seed" } | { readonly mode: "deactivate"; readonly account: Account } | null;

function ChartContent() {
  const { t } = useI18n();
  const { policy } = useAccess();
  const [activeOnly, setActiveOnly] = useState(false);
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<Active>(null);
  const [seeded, setSeeded] = useState<SeedResult | null>(null);
  const list = useAccounts(activeOnly, token);
  const close = () => setActive(null);
  const done = () => {
    close();
    setToken((n) => n + 1);
  };
  const canDefine = policy.can(SCREEN_CHART, "define");
  const title = active?.mode === "define" ? t("acc.chart.new") : active?.mode === "seed" ? t("acc.chart.seed") : t("acc.chart.deactivate");
  return (
    <Page
      title={t("acc.chart.title")}
      meta={list.items ? t("common.records", { count: list.items.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_CHART} action="define">
            <Button icon="add" onClick={() => setActive({ mode: "define" })}>{t("acc.chart.new")}</Button>
            <Button onClick={() => setActive({ mode: "seed" })}>{t("acc.chart.seed")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error} />
      {seeded ? <p className="success" role="status">{t("acc.chart.seeded", { added: seeded.added, present: seeded.alreadyPresent })}</p> : null}
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={activeOnly ? "active" : ""} onChange={(e) => setActiveOnly(e.target.value === "active")}>
            <option value="">{t("common.all")}</option>
            <option value="active">{t("fb.menu.onlyActive")}</option>
          </SelectField>
        </div>
        <DataGrid<Account>
          label={t("acc.chart.title")}
          rows={list.items}
          loading={list.loading}
          rowKey={(a) => a.code}
          rowClassName={(a) => (a.isActive ? undefined : "inactive")}
          columns={[
            { key: "code", header: t("common.code"), cell: (a) => <code>{a.code}</code> },
            { key: "name", header: t("common.name"), cell: (a) => a.name },
            { key: "kind", header: t("common.kind"), cell: (a) => t(`acc.kind.${a.kind as "Asset"}`) },
            { key: "parent", header: t("acc.chart.parent"), cell: (a) => a.parentCode ?? "—" },
            { key: "status", header: t("common.status"), cell: (a) => <Badge tone={a.isActive ? "success" : "neutral"}>{a.isActive ? t("common.active") : t("common.inactive")}</Badge> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (a) => (canDefine && a.isActive ? <Button size="small" onClick={() => setActive({ mode: "deactivate", account: a })}>{t("acc.chart.deactivate")}</Button> : null),
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={active !== null} title={title} onClose={close}>
        {active?.mode === "define" ? <DefineForm onCancel={close} onDone={done} /> : null}
        {active?.mode === "deactivate" ? <DeactivateForm account={active.account} onCancel={close} onDone={done} /> : null}
        {active?.mode === "seed" ? (
          <SeedForm
            onCancel={close}
            onDone={(result) => {
              setSeeded(result);
              done();
            }}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function ChartPage() {
  return (
    <ScreenGuard screen={SCREEN_CHART}>
      <ChartContent />
    </ScreenGuard>
  );
}
