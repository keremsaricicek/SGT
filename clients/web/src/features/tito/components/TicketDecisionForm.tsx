"use client";

import { useState } from "react";
import { formatDateTime } from "@/shared/format/format";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { SelectField } from "@/shared/ui/form";
import { Amount } from "@/shared/ui/layout";
import { lookupDecision } from "../api/decisionLookup";
import type { DecisionKind } from "../api/decisionLookup";
import { createTitoService, TITO_STATUSES } from "../api/titoService";
import type { TitoStatusCode } from "../api/titoService";

type Choice = "" | "approve" | "reject";

interface Props {
  readonly kind: DecisionKind;
  readonly ticketId: string;
  readonly onCancel: () => void;
  readonly onDone: () => void;
}

/**
 * Dört göz kararı penceresi. Talep kimlikle sunucudan doğrulanır; bekleyen ve karar verilebilir değilse
 * form açılmaz. Onay/ret için varsayılan seçim yoktur: kullanıcı açıkça seçer.
 */
export function TicketDecisionForm({ kind, ticketId, onCancel, onDone }: Props) {
  const { t, locale } = useI18n();
  const [choice, setChoice] = useState<Choice>("");
  const lookup = useApiQuery(`tito/decision#${kind}#${ticketId}`, (api) => lookupDecision(api, kind, ticketId));

  if (lookup.loading) return <p className="muted">{t("app.loading")}</p>;
  if (lookup.error) return <ProblemAlert error={lookup.error} />;
  const data = lookup.data;
  if (!data) return null;
  if (data.state === "notPending") return <p className="notice">{t("tito.decision.notPending")}</p>;
  if (data.state === "ownRequest") return <p className="notice">{t("tito.decision.ownRequest")}</p>;

  const { item, ticket } = data;
  const statusKnown = ticket !== null && (TITO_STATUSES as readonly string[]).includes(ticket.status);
  return (
    <OperationForm
      submitLabel={t("common.decide")}
      onCancel={onCancel}
      onDone={() => onDone()}
      build={(reasonCode) => {
        if (choice === "") return null;
        const approve = choice === "approve";
        return (api) =>
          kind === "void"
            ? createTitoService(api).decideVoid(ticketId, approve, reasonCode)
            : createTitoService(api).decideRedeem(ticketId, approve, reasonCode);
      }}
    >
      <dl className="span-all">
        <dt>{t("tito.col.validation")}</dt>
        <dd>{ticket?.validationNumber ?? "—"}</dd>
        <dt>{t("tito.col.asset")}</dt>
        <dd>{ticket?.assetNumber ?? "—"}</dd>
        <dt>{t("common.amount")}</dt>
        <dd>{item.amount === null ? "—" : <><span className="muted">{item.currency}</span> <Amount value={item.amount} /></>}</dd>
        <dt>{t("common.status")}</dt>
        <dd>{ticket === null ? "—" : statusKnown ? t(`tito.status.${ticket.status as TitoStatusCode}`) : ticket.status}</dd>
        <dt>{t("common.requestedAt")}</dt>
        <dd>{formatDateTime(locale, item.requestedAt)}</dd>
        <dt>{t("tito.decision.requester")}</dt>
        <dd>{t("tito.decision.otherUser")}</dd>
      </dl>
      <SelectField label={t("common.decision")} value={choice} onChange={(e) => setChoice(e.target.value as Choice)} required>
        <option value="">{t("tito.decision.choose")}</option>
        <option value="approve">{t("common.approve")}</option>
        <option value="reject">{t("common.reject")}</option>
      </SelectField>
    </OperationForm>
  );
}
