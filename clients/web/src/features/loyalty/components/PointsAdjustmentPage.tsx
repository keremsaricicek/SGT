"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { newRequestId } from "@/shared/format/decimal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PlayerLookupField } from "@/shared/lookup/PlayerLookupField";
import { Button } from "@/shared/ui/Button";
import { TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { createLoyaltyService, parsePointsDelta } from "../api/loyaltyService";
import { ProposalDecisionForm } from "./ProposalDecisionForm";

const SCREEN = "loyalty.points";

function AdjustForm({ onCancel, onDone }: { onCancel: () => void; onDone: (requestId: string) => void }) {
  const { t } = useI18n();
  const [playerId, setPlayerId] = useState("");
  const [points, setPoints] = useState("");
  const [text, setText] = useState("");
  const [requestId] = useState(newRequestId);
  return (
    <OperationForm
      submitLabel={t("points.request")}
      onCancel={onCancel}
      onDone={() => onDone(requestId)}
      build={(reasonCode) => {
        const delta = parsePointsDelta(points);
        if (!playerId || delta === null || !text.trim()) return null;
        return (api) => createLoyaltyService(api).requestPointsAdjustment({ requestId, playerId, points: delta, text: text.trim(), reasonCode });
      }}
    >
      <PlayerLookupField value={playerId} onChange={setPlayerId} />
      <TextField label={t("points.delta")} inputMode="numeric" value={points} onChange={(e) => setPoints(e.target.value)} required autoComplete="off" placeholder="-500 / 500" />
      <TextField label={t("common.note")} value={text} onChange={(e) => setText(e.target.value)} required className="span-all" maxLength={200} autoComplete="off" />
    </OperationForm>
  );
}

type Active = "request" | "decision" | null;

function PointsContent() {
  const { t } = useI18n();
  const [active, setActive] = useState<Active>(null);
  const [lastId, setLastId] = useState("");
  const close = () => setActive(null);
  return (
    <Page
      title={t("points.title")}
      meta={t("settings.fourEyes")}
      actions={
        <>
          <Can screen={SCREEN} action="adjust">
            <Button icon="add" onClick={() => setActive("request")}>{t("points.request")}</Button>
          </Can>
          <Can screen={SCREEN} action="approve">
            <Button onClick={() => setActive("decision")}>{t("common.decide")}</Button>
          </Can>
        </>
      }
    >
      {lastId ? <p className="info-note">{t("points.created")}: <code>{lastId}</code></p> : null}
      <Section>
        <p className="muted">{t("points.hint")}</p>
      </Section>
      <OperationDialog open={active !== null} title={active === "request" ? t("points.request") : t("common.decision")} onClose={close}>
        {active === "request" ? (
          <AdjustForm
            onCancel={close}
            onDone={(id) => {
              setLastId(id);
              close();
            }}
          />
        ) : null}
        {active === "decision" ? (
          <ProposalDecisionForm
            lastProposalId={lastId}
            loadPending={(api) => createLoyaltyService(api).pendingAdjustments()}
            label={t("points.requestId")}
            onCancel={close}
            onDone={close}
            decide={(id, approve, reasonCode) => (api) => createLoyaltyService(api).decidePointsAdjustment(id, approve, reasonCode)}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function PointsAdjustmentPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <PointsContent />
    </ScreenGuard>
  );
}
