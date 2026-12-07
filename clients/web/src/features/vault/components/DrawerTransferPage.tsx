"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { useMyShift } from "@/shared/cage/useMyShift";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { ShiftSlipButton } from "@/shared/print/ShiftSlipButton";
import type { ShiftSummary } from "../api/types";
import { TRANSFER_KINDS } from "../api/types";
import { useMyShiftSummary } from "../hooks/useVault";
import { TransferForm } from "./VaultForms";
import { VaultOperationsGrid } from "./VaultOperationsGrid";
import { SCREEN_TRANSFER } from "./screens";

function ShiftBalances({ shift }: { shift: ShiftSummary }) {
  const { t } = useI18n();
  return (
    <DataGrid
      label={t("vault.drawer")}
      rows={shift.balances}
      rowKey={(b) => `${b.instrument}-${b.currency}`}
      columns={[
        { key: "instrument", header: t("money.instrument"), cell: (b) => t(`instrument.${b.instrument as "Cash"}`) },
        { key: "currency", header: t("common.currency"), cell: (b) => b.currency },
        { key: "expected", header: t("vault.expected"), align: "end", cell: (b) => <Amount value={b.expected} /> },
      ]}
    />
  );
}

function TransferContent() {
  const { t, locale } = useI18n();
  const mine = useMyShift();
  const summary = useMyShiftSummary(mine.shiftId);
  const [dialog, setDialog] = useState<"DrawerIssue" | "DrawerReturn" | null>(null);
  const [token, setToken] = useState(0);
  const refresh = () => {
    summary.reload();
    setToken((n) => n + 1);
  };

  return (
    <Page
      title={t("vault.transferTitle")}
      meta={summary.data ? `${t("common.shift")}: ${formatDateTime(locale, summary.data.openedAt)}` : null}
      actions={
        <>
          <Can screen={SCREEN_TRANSFER} action="request">
            <Button icon="add" onClick={() => setDialog("DrawerIssue")}>{t("kind.DrawerIssue")}</Button>
            <Button icon="add" onClick={() => setDialog("DrawerReturn")}>{t("kind.DrawerReturn")}</Button>
          </Can>
          <ShiftSlipButton shiftId={summary.data ? mine.shiftId : null} />
          <Button icon="refresh" onClick={() => { mine.reload(); refresh(); }}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={mine.error ?? summary.error} />
      {!mine.loading && !mine.shiftId ? <p className="notice">{t("common.noShift")}</p> : null}
      {summary.data ? (
        <Section title={t("vault.drawer")} flush>
          <ShiftBalances shift={summary.data} />
        </Section>
      ) : null}
      <VaultOperationsGrid kinds={TRANSFER_KINDS} title={t("vault.transferList")} refreshToken={token} onChanged={refresh} />
      <OperationDialog open={dialog !== null} title={dialog ? t(`kind.${dialog}`) : ""} onClose={() => setDialog(null)}>
        {dialog ? (
          <TransferForm
            kind={dialog}
            defaultShiftId={mine.shiftId ?? ""}
            onCancel={() => setDialog(null)}
            onDone={() => {
              setDialog(null);
              refresh();
            }}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function DrawerTransferPage() {
  return (
    <ScreenGuard screen={SCREEN_TRANSFER}>
      <TransferContent />
    </ScreenGuard>
  );
}
