"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PlayerLookupField } from "@/shared/lookup/PlayerLookupField";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { HostPlayer } from "../api/playerCareService";
import { createPlayerCareService } from "../api/playerCareService";
import { useHostCandidates, useHostPlayers } from "../hooks/usePlayerCare";

const SCREEN = "player.host";

type Active = { kind: "assign" } | { kind: "remove"; player: HostPlayer } | null;

function HostContent() {
  const { t } = useI18n();
  const [hostId, setHostId] = useState("");
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<Active>(null);
  const [playerId, setPlayerId] = useState("");
  const candidates = useHostCandidates();
  const portfolio = useHostPlayers(hostId, token);
  const close = () => {
    setActive(null);
    setPlayerId("");
  };
  const done = () => {
    close();
    setToken((n) => n + 1);
  };
  return (
    <Page
      title={t("host.title")}
      actions={
        <>
          <Can screen={SCREEN} action="assign">
            <Button icon="personAdd" disabled={!hostId} onClick={() => setActive({ kind: "assign" })}>{t("host.assign")}</Button>
          </Can>
          <Button icon="refresh" disabled={!hostId} onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={candidates.error ?? portfolio.error} />
      <Section>
        <div className="inline-form">
          <SelectField label={t("host.host")} value={hostId} onChange={(e) => setHostId(e.target.value)}>
            <option value="">—</option>
            {(candidates.data ?? []).filter((u) => u.isActive).map((u) => (
              <option key={u.userId} value={u.userId}>{u.displayName} · {u.employeeCode}</option>
            ))}
          </SelectField>
        </div>
      </Section>
      <Section title={t("host.portfolio")} flush>
        <DataGrid<HostPlayer>
          label={t("host.portfolio")}
          rows={hostId ? portfolio.data : []}
          loading={portfolio.loading && !!hostId}
          rowKey={(p) => p.playerId}
          columns={[
            { key: "no", header: t("players.number"), cell: (p) => <code>{p.playerNumber}</code> },
            { key: "name", header: t("common.player"), cell: (p) => `${p.lastName}, ${p.firstName}` },
            {
              key: "act",
              header: "",
              cell: (p) => (
                <Can screen={SCREEN} action="assign">
                  <Button size="small" onClick={() => setActive({ kind: "remove", player: p })}>{t("host.remove")}</Button>
                </Can>
              ),
            },
          ]}
        />
      </Section>
      <OperationDialog open={active !== null} title={active?.kind === "remove" ? t("host.remove") : t("host.assign")} onClose={close}>
        {active?.kind === "assign" ? (
          <OperationForm
            submitLabel={t("host.assign")}
            onCancel={close}
            onDone={done}
            build={(reasonCode) => (playerId ? (api) => createPlayerCareService(api).assignHost(playerId, hostId, reasonCode) : null)}
          >
            <PlayerLookupField value={playerId} onChange={setPlayerId} />
          </OperationForm>
        ) : null}
        {active?.kind === "remove" ? (
          <OperationForm
            submitLabel={t("host.remove")}
            onCancel={close}
            onDone={done}
            build={(reasonCode) => (api) => createPlayerCareService(api).assignHost(active.player.playerId, null, reasonCode)}
          >
            <p className="span-all">{active.player.playerNumber} · {active.player.lastName} {active.player.firstName}</p>
          </OperationForm>
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function HostPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <HostContent />
    </ScreenGuard>
  );
}
