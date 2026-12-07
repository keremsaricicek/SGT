"use client";

import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { newRequestId } from "@/shared/format/decimal";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { PlayerLookupField } from "@/shared/lookup/PlayerLookupField";
import { createSlotOpsService } from "../api/slotOpsService";
import type { SlotSession } from "../api/slotOpsService";
import { useSlotMachines } from "../hooks/useSlot";
import { usePlayerLabels } from "../hooks/usePlayerLabels";
import { SCREEN_SESSIONS } from "../screens";
import type { SlotMachine } from "../api/slotService";
import { MachineSelectField } from "./MachineSelectField";

type Active = { readonly mode: "card-in" } | { readonly mode: "card-out"; readonly session: SlotSession } | null;

function CardInForm({ machines, onCancel, onDone }: { machines: readonly SlotMachine[]; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [machineId, setMachineId] = useState("");
  const [playerId, setPlayerId] = useState("");
  const [sessionId] = useState(() => newRequestId());
  return (
    <OperationForm
      submitLabel={t("slot.session.cardIn")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const machine = machines.find((m) => m.machineId === machineId);
        if (!machine || !playerId) return null;
        return (api) => createSlotOpsService(api).cardIn({ sessionId, assetNumber: machine.assetNumber, playerId }, reasonCode);
      }}
    >
      <MachineSelectField machines={machines} value={machineId} onChange={setMachineId} required />
      <PlayerLookupField value={playerId} onChange={setPlayerId} label={t("slot.session.pickPlayer")} />
      <p className="hint span-all">{t("slot.session.cardInHint")}</p>
    </OperationForm>
  );
}

function CardOutForm({ session, onCancel, onDone }: { session: SlotSession; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  return (
    <OperationForm
      submitLabel={t("slot.session.cardOut")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (api) => createSlotOpsService(api).cardOut(session.sessionId, reasonCode)}
    >
      <p className="hint span-all">{t("slot.session.cardOutHint")}</p>
    </OperationForm>
  );
}

function SessionsContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [openOnly, setOpenOnly] = useState(true);
  const [playerFilter, setPlayerFilter] = useState("");
  const [active, setActive] = useState<Active>(null);
  const machines = useSlotMachines(0);
  const list = useApiQuery(`slot/sessions#${openOnly}#${playerFilter}`, (api) =>
    createSlotOpsService(api).sessions(openOnly, playerFilter || null),
  );
  const labels = usePlayerLabels((list.data ?? []).map((s) => s.playerId));
  const close = () => setActive(null);
  const done = () => {
    close();
    list.reload();
  };
  const canCardIn = policy.can(SCREEN_SESSIONS, "card_in");
  const canCardOut = policy.can(SCREEN_SESSIONS, "card_out");

  return (
    <Page
      title={t("slot.session.title")}
      meta={list.data ? t("common.records", { count: list.data.length }) : null}
      actions={
        <>
          {canCardIn ? <Button icon="add" onClick={() => setActive({ mode: "card-in" })}>{t("slot.session.cardIn")}</Button> : null}
          <Button icon="refresh" onClick={() => list.reload()}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? machines.error} />
      <Section flush>
        <div className="grid-filter">
          <label className="field">
            <span>{t("slot.session.openOnly")}</span>
            <input type="checkbox" checked={openOnly} onChange={(e) => setOpenOnly(e.target.checked)} />
          </label>
          <PlayerLookupField value={playerFilter} onChange={setPlayerFilter} label={t("slot.session.playerFilter")} />
        </div>
        <DataGrid<SlotSession>
          label={t("slot.session.title")}
          rows={list.data}
          loading={list.loading}
          rowKey={(s) => s.sessionId}
          columns={[
            { key: "asset", header: t("slot.inventory.assetNumber"), cell: (s) => <strong>{s.assetNumber}</strong> },
            { key: "player", header: t("common.player"), cell: (s) => labels.get(s.playerId) ?? "—" },
            { key: "started", header: t("slot.session.started"), cell: (s) => formatDateTime(locale, s.startedAt) },
            { key: "coinIn", header: t("slot.field.coinIn"), align: "end", cell: (s) => <Amount value={s.coinIn ?? "0"} /> },
            { key: "coinOut", header: t("slot.field.coinOut"), align: "end", cell: (s) => <Amount value={s.coinOut ?? "0"} /> },
            { key: "games", header: t("slot.field.games"), align: "end", cell: (s) => s.gamesPlayed ?? "—" },
            { key: "win", header: t("slot.session.theoreticalWin"), align: "end", cell: (s) => <Amount value={s.theoreticalWin ?? "0"} /> },
            {
              key: "state",
              header: t("common.status"),
              cell: (s) => (s.endedAt ? <Badge tone="neutral">{t("slot.session.closed")}</Badge> : <Badge tone="info">{t("status.Open")}</Badge>),
            },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (s) =>
                canCardOut && !s.endedAt ? (
                  <Button size="small" onClick={() => setActive({ mode: "card-out", session: s })}>{t("slot.session.cardOut")}</Button>
                ) : null,
            },
          ]}
        />
      </Section>

      <OperationDialog open={active?.mode === "card-in"} title={t("slot.session.cardInTitle")} onClose={close}>
        {active?.mode === "card-in" ? <CardInForm machines={machines.data ?? []} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
      <OperationDialog open={active?.mode === "card-out"} title={t("slot.session.cardOutTitle")} onClose={close}>
        {active?.mode === "card-out" ? <CardOutForm session={active.session} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function SessionsPage() {
  return (
    <ScreenGuard screen={SCREEN_SESSIONS}>
      <SessionsContent />
    </ScreenGuard>
  );
}
