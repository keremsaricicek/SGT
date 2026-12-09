"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { VaultLine } from "../api/types";
import { EXTERNAL_KINDS } from "../api/types";
import { useVaultConsistency, useVaultStock } from "../hooks/useVault";
import { ExternalForm } from "./VaultForms";
import { VaultOperationsGrid } from "./VaultOperationsGrid";
import { SCREEN_COUNT, SCREEN_EXTERNAL, SCREEN_VAULT } from "./screens";

type Dialogs = "ExternalIn" | "ExternalOut" | "Count" | null;

function VaultContent() {
  const { t, locale } = useI18n();
  const stock = useVaultStock();
  const consistency = useVaultConsistency();
  const [dialog, setDialog] = useState<Dialogs>(null);
  const [token, setToken] = useState(0);
  const refresh = () => {
    stock.reload();
    consistency.reload();
    setToken((n) => n + 1);
  };
  const done = () => {
    setDialog(null);
    refresh();
  };
  const check = consistency.data;

  return (
    <Page
      title={t("vault.title")}
      meta={check ? <><Badge tone={check.consistent ? "success" : "danger"}>{check.consistent ? t("vault.consistent") : t("vault.inconsistent")}</Badge> {formatDateTime(locale, check.checkedAt)}</> : null}
      actions={
        <>
          <Can screen={SCREEN_EXTERNAL} action="request">
            <Button icon="add" onClick={() => setDialog("ExternalIn")}>{t("kind.ExternalIn")}</Button>
            <Button icon="add" onClick={() => setDialog("ExternalOut")}>{t("kind.ExternalOut")}</Button>
          </Can>
          <Can screen={SCREEN_COUNT} action="request">
            <Button icon="add" onClick={() => setDialog("Count")}>{t("kind.Count")}</Button>
          </Can>
          <Button icon="refresh" onClick={refresh}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={stock.error ?? consistency.error} />
      <div className="columns">
        <Section title={t("vault.stock")} flush>
          <DataGrid<VaultLine>
            label={t("vault.stock")}
            rows={stock.data?.balances}
            loading={stock.loading}
            rowKey={(l) => `${l.instrument}-${l.currency}`}
            columns={[
              { key: "instrument", header: t("money.instrument"), cell: (l) => t(`instrument.${l.instrument as "Cash"}`) },
              { key: "currency", header: t("common.currency"), cell: (l) => l.currency },
              { key: "amount", header: t("common.amount"), align: "end", cell: (l) => <Amount value={l.amount} /> },
            ]}
          />
        </Section>
        <Section title={t("vault.consistency")} flush>
          <DataGrid
            label={t("vault.consistency")}
            rows={check?.lines}
            loading={consistency.loading}
            rowKey={(l) => `${l.instrument}-${l.currency}`}
            columns={[
              { key: "instrument", header: t("money.instrument"), cell: (l) => t(`instrument.${l.instrument as "Cash"}`) },
              { key: "currency", header: t("common.currency"), cell: (l) => l.currency },
              { key: "balance", header: t("vault.balance"), align: "end", cell: (l) => <Amount value={l.balance} /> },
              { key: "ledger", header: t("vault.ledgerTotal"), align: "end", cell: (l) => <Amount value={l.ledgerTotal} /> },
              { key: "diff", header: t("vault.difference"), align: "end", cell: (l) => <Amount value={l.difference ?? 0} signed /> },
            ]}
          />
        </Section>
      </div>
      <VaultOperationsGrid kinds={EXTERNAL_KINDS} title={t("common.operations")} refreshToken={token} onChanged={refresh} />
      <OperationDialog open={dialog !== null} title={dialog ? t(`kind.${dialog}`) : ""} onClose={() => setDialog(null)}>
        {dialog ? <ExternalForm kind={dialog} onCancel={() => setDialog(null)} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function VaultPage() {
  return (
    <ScreenGuard screen={SCREEN_VAULT}>
      <VaultContent />
    </ScreenGuard>
  );
}
