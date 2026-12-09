"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { parsePositiveAmount } from "@/shared/format/decimal";
import { formatDateTime, formatInteger } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { SelectField, TextField } from "@/shared/ui/form";
import { Amount, Loading, Page, Section } from "@/shared/ui/layout";
import { AmountField } from "@/shared/ui/MoneyFields";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { SeatChips } from "../api/floorService";
import { createFloorService, signedChipDelta, sortSeats } from "../api/floorService";
import { useDeviceKey, useFloorTables, useTableChips } from "../hooks/useFloor";
import { SCREEN_HANDS, SCREEN_RATING } from "./screens";

const DEFAULT_HAND_REASON = "HAND_RESULT";

type Direction = "win" | "loss";
type Active = { readonly mode: "hand" | "chips" | "finish"; readonly seat: SeatChips } | null;

function seatTitle(seat: SeatChips): string {
  return `${seat.seat ?? "–"} · ${seat.playerNumber ?? ""}`.trim();
}

function HandForm({ seat, deviceKey, onCancel, onDone }: { seat: SeatChips; deviceKey: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [direction, setDirection] = useState<Direction>("win");
  const [bet, setBet] = useState("");
  const [amount, setAmount] = useState("");
  const requestId = useRequestId(JSON.stringify([seat.ratingId, direction, bet, amount]));
  return (
    <div className="tablet-form">
      <OperationForm
        submitLabel={t("inspector.save")}
        defaultReasonCode={DEFAULT_HAND_REASON}
        onCancel={onCancel}
        onDone={onDone}
        build={(reasonCode) => {
          const betValue = parsePositiveAmount(bet);
          const delta = signedChipDelta(direction, amount);
          if (!betValue || !delta || !deviceKey) return null;
          return (api) => createFloorService(api).recordHand(deviceKey, seat.ratingId, { requestId, bet: betValue, chipDelta: delta, reasonCode });
        }}
      >
        <p className="span-all">
          {t("inspector.chipsInFront")}: <strong><Amount value={seat.chipsInFront} /></strong>
        </p>
        <div className="segmented span-all" role="group" aria-label={t("inspector.result")}>
          <Button variant={direction === "win" ? "primary" : "default"} aria-pressed={direction === "win"} onClick={() => setDirection("win")}>
            {t("inspector.win")}
          </Button>
          <Button variant={direction === "loss" ? "danger" : "default"} aria-pressed={direction === "loss"} onClick={() => setDirection("loss")}>
            {t("inspector.loss")}
          </Button>
        </div>
        <AmountField label={t("inspector.bet")} value={bet} onChange={setBet} autoFocus />
        <AmountField label={t("inspector.chipChange")} value={amount} onChange={setAmount} />
      </OperationForm>
    </div>
  );
}

function ChipsForm({ seat, deviceKey, onCancel, onDone }: { seat: SeatChips; deviceKey: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [direction, setDirection] = useState<"win" | "loss">("win");
  const [amount, setAmount] = useState("");
  const requestId = useRequestId(JSON.stringify([seat.ratingId, direction, amount]));
  return (
    <div className="tablet-form">
      <OperationForm
        submitLabel={t("inspector.saveChips")}
        onCancel={onCancel}
        onDone={onDone}
        build={(reasonCode) => {
          const delta = signedChipDelta(direction, amount);
          if (!delta || !deviceKey) return null;
          return (api) => createFloorService(api).adjustChips(deviceKey, seat.ratingId, { requestId, chipDelta: delta, reasonCode });
        }}
      >
        <SelectField label={t("inspector.direction")} value={direction} onChange={(e) => setDirection(e.target.value as Direction)}>
          <option value="win">{t("inspector.chipsIn")}</option>
          <option value="loss">{t("inspector.chipsOut")}</option>
        </SelectField>
        <AmountField label={t("inspector.chipChange")} value={amount} onChange={setAmount} />
      </OperationForm>
    </div>
  );
}

function FinishForm({ seat, deviceKey, onCancel, onDone }: { seat: SeatChips; deviceKey: string; onCancel: () => void; onDone: () => void }) {
  const { t, locale } = useI18n();
  return (
    <div className="tablet-form">
      <OperationForm
        submitLabel={t("inspector.finish")}
        onCancel={onCancel}
        onDone={onDone}
        build={(reasonCode) => (deviceKey ? (api) => createFloorService(api).finishFromHands(deviceKey, seat.ratingId, reasonCode) : null)}
      >
        <p className="span-all">
          {t("inspector.finishHint", { hands: formatInteger(locale, seat.handCount) })}
        </p>
      </OperationForm>
    </div>
  );
}

function InspectorContent() {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const [tableId, setTableId] = useState("");
  const [deviceKey, setDeviceKey] = useState("");
  const [storedKey, storeKey] = useDeviceKey();
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<Active>(null);
  const tables = useFloorTables();
  const chips = useTableChips(tableId, token);
  const key = deviceKey || storedKey;
  const close = () => setActive(null);
  const done = () => {
    close();
    setToken((n) => n + 1);
  };
  const openTables = (tables.data ?? []).filter((x) => x.isOpen);
  const canHand = policy.can(SCREEN_HANDS, "record");
  const seats = sortSeats(chips.data?.players ?? []);

  return (
    <Page
      title={t("inspector.title")}
      meta={chips.data ? `${chips.data.code} · ${chips.data.currency}` : null}
      actions={<Button icon="refresh" onClick={() => setToken((n) => n + 1)}>{t("common.refresh")}</Button>}
    >
      <ProblemAlert error={tables.error ?? chips.error} />
      <Section>
        <div className="form-grid tablet-form">
          <SelectField label={t("inspector.table")} value={tableId} onChange={(e) => setTableId(e.target.value)}>
            <option value="">—</option>
            {openTables.map((x) => (
              <option key={x.tableId} value={x.tableId}>
                {x.code} · {x.gameType} · {x.currency}
              </option>
            ))}
          </SelectField>
          <TextField
            label={t("inspector.deviceKey")}
            type="password"
            value={key}
            onChange={(e) => {
              setDeviceKey(e.target.value);
              storeKey(e.target.value);
            }}
            autoComplete="off"
          />
        </div>
        <p className="muted">{t("inspector.deviceKeyHint")}</p>
      </Section>
      <Loading show={chips.loading && !chips.data} />
      {chips.data ? (
        <Section title={t("inspector.seats")} aside={t("common.records", { count: seats.length })}>
          {seats.length === 0 ? <p className="muted">{t("inspector.noSeats")}</p> : null}
          <div className="seat-grid tablet">
            {seats.map((seat) => (
              <article key={seat.ratingId} className="seat-tile">
                <button type="button" className="seat-main" disabled={!canHand || !key} onClick={() => setActive({ mode: "hand", seat })}>
                  <span className="seat-no">{seat.seat ?? "–"}</span>
                  <span className="seat-player">{seat.playerNumber ?? "—"}</span>
                  <span className="seat-chips tabular">
                    <Amount value={seat.chipsInFront} />
                  </span>
                  <span className="seat-meta">
                    {t("inspector.hands")}: {formatInteger(locale, seat.handCount)}
                    {seat.lastEntryAt ? ` · ${formatDateTime(locale, seat.lastEntryAt)}` : ""}
                  </span>
                </button>
                <div className="seat-actions">
                  <Can screen={SCREEN_HANDS} action="record">
                    <Button size="small" disabled={!key} onClick={() => setActive({ mode: "chips", seat })}>{t("inspector.chipsMove")}</Button>
                  </Can>
                  <Can screen={SCREEN_RATING} action="finish">
                    <Button size="small" disabled={!key} onClick={() => setActive({ mode: "finish", seat })}>{t("inspector.finish")}</Button>
                  </Can>
                </div>
              </article>
            ))}
          </div>
        </Section>
      ) : null}
      <OperationDialog open={active !== null} title={active ? `${t(`inspector.mode.${active.mode}`)} · ${seatTitle(active.seat)}` : ""} onClose={close}>
        {active?.mode === "hand" ? <HandForm seat={active.seat} deviceKey={key} onCancel={close} onDone={done} /> : null}
        {active?.mode === "chips" ? <ChipsForm seat={active.seat} deviceKey={key} onCancel={close} onDone={done} /> : null}
        {active?.mode === "finish" ? <FinishForm seat={active.seat} deviceKey={key} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

export function InspectorPage() {
  return (
    <ScreenGuard screen={SCREEN_HANDS}>
      <InspectorContent />
    </ScreenGuard>
  );
}
