"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useApi } from "@/shared/api/ApiProvider";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { label } from "@/shared/i18n/dynamicLabel";
import { Button } from "@/shared/ui/Button";
import { Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createAssistantService } from "../api/assistantService";
import type { ChatMessage, ProposalOffer } from "../api/assistantService";
import { SCREEN_ASSISTANT_CHAT, SCREEN_ASSISTANT_HISTORY } from "./screens";

/** Öneri kartı: kullanıcı onaylar ya da reddeder; işlem asistan aracılığıyla etiketiyle gösterilir. */
function ProposalCard({ proposal, onDone }: { proposal: ProposalOffer; onDone: (message: string) => void }) {
  const { t, locale } = useI18n();
  const api = useApi();
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const act = async (confirm: boolean) => {
    setBusy(true);
    setError(null);
    try {
      if (confirm) {
        const resultId = await api.run((a) => createAssistantService(a).confirm(proposal.id));
        onDone(`${t("assistant.proposal.confirmed")} (${resultId.slice(0, 8)})`);
      } else {
        await api.run((a) => createAssistantService(a).cancel(proposal.id));
        onDone(t("assistant.proposal.cancelled"));
      }
    } catch (e: unknown) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };
  return (
    <section className="panel subform" aria-label={t("assistant.proposal.title")}>
      <p>
        <span className="tag">{t("assistant.viaAssistant")}</span> {label(t, `assistant.kind.${proposal.kind}`)}
      </p>
      <p>{proposal.summary}</p>
      <p className="muted">{t("assistant.proposal.expires")}: {formatDateTime(locale, proposal.expiresAt)}</p>
      <div className="form-actions">
        <Can screen={SCREEN_ASSISTANT_CHAT} action="confirm">
          <Button variant="primary" disabled={busy} onClick={() => void act(true)}>{t("assistant.proposal.confirm")}</Button>
        </Can>
        <Button disabled={busy} onClick={() => void act(false)}>{t("assistant.proposal.reject")}</Button>
      </div>
      <ProblemAlert error={error} />
    </section>
  );
}

function AssistantContent() {
  const { t, locale } = useI18n();
  const api = useApi();
  const [sessionId, setSessionId] = useState<string | null>(null);
  const [messages, setMessages] = useState<ChatMessage[]>([]);
  const [proposal, setProposal] = useState<ProposalOffer | null>(null);
  const [draft, setDraft] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [token, setToken] = useState(0);
  const history = useApiQuery(`assistant/sessions#${token}`, (a) => createAssistantService(a).sessions());

  const open = async (id: string) => {
    setError(null);
    try {
      const view = await api.run((a) => createAssistantService(a).session(id));
      setSessionId(view.id);
      setMessages(view.messages);
      setProposal(null);
    } catch (e: unknown) {
      setError(e);
    }
  };

  const send = async () => {
    const message = draft.trim();
    if (!message || busy) return;
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      const reply = await api.run((a) => createAssistantService(a).chat(sessionId, message));
      setSessionId(reply.sessionId);
      setDraft("");
      setProposal(reply.proposal ?? null);
      const view = await api.run((a) => createAssistantService(a).session(reply.sessionId));
      setMessages(view.messages);
      setToken((n) => n + 1);
    } catch (e: unknown) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  const remove = async (id: string) => {
    try {
      await api.run((a) => createAssistantService(a).deleteSession(id));
      if (id === sessionId) {
        setSessionId(null);
        setMessages([]);
        setProposal(null);
      }
      setToken((n) => n + 1);
    } catch (e: unknown) {
      setError(e);
    }
  };

  return (
    <Page title={t("screen.assistant.chat")}>
      <ProblemAlert error={error} />
      <div className="columns">
        <Section flush title={t("assistant.history.title")}>
          <ul className="list">
            {(history.data ?? []).map((s) => (
              <li key={s.id} className="row-actions">
                <button type="button" className="btn small" aria-current={s.id === sessionId ? "true" : undefined} onClick={() => void open(s.id)}>
                  {formatDateTime(locale, s.lastActivityAt)} · {t("assistant.history.count", { count: s.messageCount })}
                </button>
                <Can screen={SCREEN_ASSISTANT_CHAT} action="delete">
                  <Button size="small" onClick={() => void remove(s.id)}>{t("common.remove")}</Button>
                </Can>
              </li>
            ))}
          </ul>
          {history.data && history.data.length === 0 ? <p className="empty">{t("common.noRecords")}</p> : null}
          <Can screen={SCREEN_ASSISTANT_HISTORY} action="purge">
            <Button size="small" onClick={() => void api.run((a) => createAssistantService(a).purgeHistory()).then(() => { setToken((n) => n + 1); setNotice(t("assistant.history.purged")); }, setError)}>
              {t("assistant.history.purge")}
            </Button>
          </Can>
        </Section>
        <Section title={t("assistant.chat.title")}>
          <ol className="chat-log" aria-live="polite">
            {messages.map((m, index) => (
              <li key={`${m.at}-${index}`} className={`chat-${m.role.toLowerCase()}`}>
                <span className="muted">{label(t, `assistant.role.${m.role}`)} · {formatDateTime(locale, m.at)}</span>
                <p>{m.content}</p>
              </li>
            ))}
          </ol>
          {proposal ? <ProposalCard proposal={proposal} onDone={(text) => { setProposal(null); setNotice(text); setToken((n) => n + 1); }} /> : null}
          {notice ? <p className="success" role="status">{notice}</p> : null}
          <form className="action-form" onSubmit={(e) => { e.preventDefault(); void send(); }}>
            <label className="field">
              <span>{t("assistant.chat.input")}</span>
              <textarea value={draft} onChange={(e) => setDraft(e.target.value)} rows={3} maxLength={2000} />
            </label>
            <div className="form-actions">
              <Button type="submit" variant="primary" disabled={busy || !draft.trim()}>{t("assistant.chat.send")}</Button>
              <Button onClick={() => { setSessionId(null); setMessages([]); setProposal(null); }}>{t("assistant.chat.new")}</Button>
            </div>
          </form>
        </Section>
      </div>
    </Page>
  );
}

export function AssistantPage() {
  return (
    <ScreenGuard screen={SCREEN_ASSISTANT_CHAT}>
      <AssistantContent />
    </ScreenGuard>
  );
}
