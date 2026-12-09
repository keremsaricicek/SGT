"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useCurrentUserId } from "@/shared/auth/useCurrentUserId";
import { newRequestId, parsePositiveAmount } from "@/shared/format/decimal";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useT } from "@/shared/i18n/I18nProvider";
import { PlayerLookupField } from "@/shared/lookup/PlayerLookupField";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { TextField } from "@/shared/ui/form";
import { Amount, Page, Section } from "@/shared/ui/layout";
import { AmountField, CurrencyField } from "@/shared/ui/MoneyFields";
import type { ApiCall } from "@/shared/ui/OperationForm";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import type { DefineTournamentInput, StandingView, TournamentView } from "../api/promoService";
import { createTournamentService } from "../api/promoService";

const SCREEN = "loyalty.tournaments";

/** Ödül yüzdeleri virgülle ayrılmış metin: her biri pozitif, toplamı en çok 100. */
function parsePrizePercents(text: string): number[] | null {
  const parts = text.split(",").map((p) => p.trim()).filter(Boolean);
  if (parts.length === 0) return null;
  const values = parts.map(Number);
  if (values.some((v) => !Number.isFinite(v) || v <= 0)) return null;
  return values.reduce((a, b) => a + b, 0) <= 100 ? values : null;
}

function DefineForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const [tournamentId] = useState(newRequestId);
  const [name, setName] = useState("");
  const [fee, setFee] = useState("");
  const [currency, setCurrency] = useState("TRY");
  const [maxPlayers, setMaxPlayers] = useState("");
  const [prizes, setPrizes] = useState("50,30,20");
  return (
    <OperationForm
      submitLabel={t("tournament.define")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const entryFee = parsePositiveAmount(fee);
        const max = Number(maxPlayers);
        const percents = parsePrizePercents(prizes);
        if (!name.trim() || !entryFee || !Number.isInteger(max) || max < 2 || !percents) return null;
        const body: DefineTournamentInput = { tournamentId, name: name.trim(), entryFee, currency, maxPlayers: max, prizePercents: percents, reasonCode };
        return (api) => createTournamentService(api).define(body);
      }}
    >
      <TextField label={t("tournament.name")} value={name} onChange={(e) => setName(e.target.value)} required className="span-all" />
      <AmountField label={t("tournament.entryFee")} value={fee} onChange={setFee} />
      <CurrencyField value={currency} onChange={setCurrency} />
      <TextField label={t("tournament.maxPlayers")} type="number" min={2} value={maxPlayers} onChange={(e) => setMaxPlayers(e.target.value)} required />
      <TextField label={t("tournament.prizePercents")} value={prizes} onChange={(e) => setPrizes(e.target.value)} required />
    </OperationForm>
  );
}

/** Oyuncu seçen işlemler (kayıt, çekilme, skor) ortak form: oyuncu arama + gerekçe; skor alanı isteğe bağlı. */
function PlayerActionForm({
  submitLabel,
  withScore = false,
  onCancel,
  onDone,
  build,
}: {
  submitLabel: string;
  withScore?: boolean;
  onCancel: () => void;
  onDone: () => void;
  build: (playerId: string, score: number, requestId: string, reasonCode: string) => ApiCall | null;
}) {
  const t = useT();
  const [playerId, setPlayerId] = useState("");
  const [score, setScore] = useState("");
  const requestId = useRequestId(`${playerId}:${score}`);
  return (
    <OperationForm
      submitLabel={submitLabel}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        if (!playerId) return null;
        const numeric = withScore ? Number(score) : 0;
        if (withScore && (score.trim() === "" || !Number.isFinite(numeric))) return null;
        return build(playerId, numeric, requestId, reasonCode);
      }}
    >
      <PlayerLookupField value={playerId} onChange={setPlayerId} />
      {withScore ? <TextField label={t("tournament.score")} type="number" step="any" value={score} onChange={(e) => setScore(e.target.value)} required /> : null}
    </OperationForm>
  );
}

type Active =
  | { readonly kind: "define" }
  | { readonly kind: "register" | "withdraw" | "score" | "start" | "finishRequest" | "finishDecision" }
  | null;

function TournamentsContent() {
  const t = useT();
  const { policy: access } = useAccess();
  const [token, setToken] = useState(0);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [active, setActive] = useState<Active>(null);
  const [message, setMessage] = useState("");
  const me = useCurrentUserId();
  const list = useApiQuery(`loyalty/tournaments#${token}`, (api) => createTournamentService(api).list());
  const selected: TournamentView | undefined = list.data?.find((x) => x.id === selectedId);
  const standingsKey = selected && access.canView(SCREEN) ? `loyalty/tournaments/${selected.id}/standings#${token}` : null;
  const standings = useApiQuery(standingsKey, (api) => createTournamentService(api).standings(selected?.id ?? ""));
  const close = () => setActive(null);
  const done = (text = "") => {
    close();
    setMessage(text);
    setToken((n) => n + 1);
  };

  return (
    <Page
      title={t("tournament.title")}
      meta={list.data ? t("common.records", { count: list.data.length }) : null}
      actions={
        <>
          <Can screen={SCREEN} action="define">
            <Button icon="add" onClick={() => setActive({ kind: "define" })}>{t("tournament.define")}</Button>
          </Can>
          <Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={list.error ?? standings.error} />
      {message ? <p className="info-note">{message}</p> : null}
      <Section title={t("tournament.list")} flush>
        <DataGrid<TournamentView>
          label={t("tournament.list")}
          rows={list.data}
          loading={list.loading}
          rowKey={(x) => x.id}
          rowClassName={(x) => (x.id === selectedId ? "row-selected" : undefined)}
          columns={[
            { key: "name", header: t("tournament.name"), className: "wrap", cell: (x) => x.name },
            { key: "fee", header: t("tournament.entryFee"), align: "end", cell: (x) => <><span className="muted">{x.currency}</span> <Amount value={x.entryFee} /></> },
            { key: "seats", header: t("tournament.registered"), align: "end", cell: (x) => `${x.registered} / ${x.maxPlayers}` },
            { key: "pool", header: t("tournament.prizePool"), align: "end", cell: (x) => <><span className="muted">{x.currency}</span> <Amount value={x.prizePool} /></> },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "select",
              header: <span className="visually-hidden">{t("common.details")}</span>,
              className: "actions",
              cell: (x) => (
                <Button size="small" aria-pressed={x.id === selectedId} onClick={() => setSelectedId(x.id)}>
                  {t("common.details")}
                </Button>
              ),
            },
          ]}
        />
      </Section>
      {selected ? (
        <Section title={selected.name} aside={<StatusBadge status={selected.status} />}>
          {selected.finishRequestedByName ? (
            <p className="muted">
              {t("tournament.finishRequestedBy")}: {selected.finishRequestedByName}
            </p>
          ) : null}
          <div className="row-actions">
            {selected.status === "Registration" ? (
              <>
                <Can screen={SCREEN} action="register">
                  <Button onClick={() => setActive({ kind: "register" })}>{t("tournament.register")}</Button>
                </Can>
                <Can screen={SCREEN} action="withdraw">
                  <Button onClick={() => setActive({ kind: "withdraw" })}>{t("tournament.withdraw")}</Button>
                </Can>
                <Can screen={SCREEN} action="score">
                  <Button onClick={() => setActive({ kind: "start" })}>{t("tournament.start")}</Button>
                </Can>
              </>
            ) : null}
            {selected.status === "Running" ? (
              <>
                <Can screen={SCREEN} action="score">
                  <Button onClick={() => setActive({ kind: "score" })}>{t("tournament.score")}</Button>
                  <Button onClick={() => setActive({ kind: "finishRequest" })}>{t("tournament.requestFinish")}</Button>
                </Can>
              </>
            ) : null}
            {selected.status === "FinishPending" && access.can(SCREEN, "approve_prizes") && selected.finishRequestedBy !== me ? (
              <Button onClick={() => setActive({ kind: "finishDecision" })}>{t("tournament.decideFinish")}</Button>
            ) : null}
          </div>
        </Section>
      ) : null}
      {selected && access.canView(SCREEN) ? (
        <Section title={t("tournament.standings")} flush>
          <DataGrid<StandingView>
            label={t("tournament.standings")}
            rows={standings.data}
            loading={standings.loading}
            rowKey={(s) => `${s.place}-${s.playerId}`}
            columns={[
              { key: "place", header: t("tournament.place"), align: "end", cell: (s) => s.place },
              { key: "number", header: t("tournament.playerNumber"), cell: (s) => s.playerNumber ?? "—" },
              { key: "name", header: t("tournament.playerName"), className: "wrap", cell: (s) => s.playerName ?? "—" },
              { key: "score", header: t("tournament.scoreValue"), align: "end", cell: (s) => <Amount value={s.score} /> },
              { key: "prize", header: t("tournament.prize"), align: "end", cell: (s) => (s.prize == null ? "—" : <Amount value={s.prize} />) },
            ]}
          />
        </Section>
      ) : null}
      <OperationDialog
        open={active !== null}
        title={
          active?.kind === "define" ? t("tournament.define")
          : active?.kind === "register" ? t("tournament.register")
          : active?.kind === "withdraw" ? t("tournament.withdraw")
          : active?.kind === "score" ? t("tournament.score")
          : active?.kind === "start" ? t("tournament.start")
          : active?.kind === "finishRequest" ? t("tournament.requestFinish")
          : t("tournament.decideFinish")
        }
        onClose={close}
      >
        {active?.kind === "define" ? <DefineForm onCancel={close} onDone={() => done(t("tournament.created"))} /> : null}
        {active?.kind === "register" && selected ? (
          <PlayerActionForm submitLabel={t("tournament.register")} onCancel={close} onDone={() => done()} build={(playerId, _s, registrationId, reasonCode) => (api) => createTournamentService(api).register(selected.id, registrationId, playerId, reasonCode)} />
        ) : null}
        {active?.kind === "withdraw" && selected ? (
          <PlayerActionForm submitLabel={t("tournament.withdraw")} onCancel={close} onDone={() => done()} build={(playerId, _s, _r, reasonCode) => (api) => createTournamentService(api).withdraw(selected.id, playerId, reasonCode)} />
        ) : null}
        {active?.kind === "score" && selected ? (
          <PlayerActionForm withScore submitLabel={t("tournament.score")} onCancel={close} onDone={() => done()} build={(playerId, score, _r, reasonCode) => (api) => createTournamentService(api).score(selected.id, playerId, score, reasonCode)} />
        ) : null}
        {active?.kind === "start" && selected ? (
          <OperationForm submitLabel={t("tournament.start")} onCancel={close} onDone={() => done()} build={(reasonCode) => (api) => createTournamentService(api).start(selected.id, reasonCode)}>
            <p className="span-all">{selected.name}</p>
          </OperationForm>
        ) : null}
        {active?.kind === "finishRequest" && selected ? (
          <OperationForm submitLabel={t("tournament.requestFinish")} onCancel={close} onDone={() => done(t("tournament.finishRequested"))} build={(reasonCode) => (api) => createTournamentService(api).requestFinish(selected.id, reasonCode)}>
            <p className="span-all">{selected.name}</p>
          </OperationForm>
        ) : null}
        {active?.kind === "finishDecision" && selected ? (
          <DecisionForm onCancel={close} onDone={() => done()} decide={(approve, reasonCode) => (api) => createTournamentService(api).decideFinish(selected.id, approve, reasonCode)}>
            <p className="span-all">{selected.name}</p>
          </DecisionForm>
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function TournamentsPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <TournamentsContent />
    </ScreenGuard>
  );
}
