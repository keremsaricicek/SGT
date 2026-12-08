"use client";

import { useEffect, useId, useRef, useState } from "react";
import type { MouseEvent as ReactMouseEvent } from "react";
import { Can, useAccess } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useApiMutation } from "@/shared/hooks/useApiMutation";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { useRefreshTicker } from "@/shared/hooks/useRefreshTicker";
import type { Translate } from "@/shared/i18n/I18nProvider";
import { useI18n, useT } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/tr";
import { Button } from "@/shared/ui/Button";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { SelectField, TextField } from "@/shared/ui/form";
import type { AnnounceInput, NotificationView } from "../api/notificationsService";
import { createNotificationsService } from "../api/notificationsService";

const SCREEN = "admin.notifications";
const REFRESH_MS = 60_000;
const SEVERITY_KEYS: Record<string, MessageKey> = {
  Info: "notif.severity.Info",
  Warning: "notif.severity.Warning",
  Critical: "notif.severity.Critical",
};

function severityLabel(t: Translate, code: string): string {
  const key = SEVERITY_KEYS[code];
  return key ? t(key) : code;
}

function AnnounceForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const t = useT();
  const [severity, setSeverity] = useState("Info");
  const [title, setTitle] = useState("");
  const [body, setBody] = useState("");
  const announcementId = useRequestId(JSON.stringify([severity, title, body]));
  return (
    <OperationForm
      submitLabel={t("notif.announce")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const value = title.trim();
        const text = body.trim();
        if (!value || !text || value.length > 120 || text.length > 500) return null;
        const input: AnnounceInput = { announcementId, severity, title: value, body: text, reasonCode };
        return (api) => createNotificationsService(api).announce(input);
      }}
    >
      <SelectField label={t("notif.severity")} value={severity} onChange={(e) => setSeverity(e.target.value)} required>
        {Object.entries(SEVERITY_KEYS).map(([code, key]) => (
          <option key={code} value={code}>
            {t(key)}
          </option>
        ))}
      </SelectField>
      <TextField label={t("notif.announceTitle")} value={title} maxLength={120} onChange={(e) => setTitle(e.target.value)} required className="span-all" />
      <TextField label={t("notif.announceBody")} value={body} maxLength={500} onChange={(e) => setBody(e.target.value)} required className="span-all" />
    </OperationForm>
  );
}

/** Üst çubukta bildirim zili: okunmamış sayısı, liste, okundu, hepsini okundu, duyuru (Spec 076). */
export function NotificationBell() {
  const t = useT();
  const { locale } = useI18n();
  const { policy } = useAccess();
  const [open, setOpen] = useState(false);
  const [announcing, setAnnouncing] = useState(false);
  const [unreadTick, bumpUnread] = useRefreshTicker(true, REFRESH_MS);
  const [listToken, setListToken] = useState(0);
  const rootRef = useRef<HTMLDivElement>(null);
  const panelId = useId();
  const unread = useApiQuery(`notifications/unread#${unreadTick}`, (api) => createNotificationsService(api).unreadCount());
  const list = useCursorList<NotificationView>(open ? `notifications/list#${listToken}` : null, (api, cursor) =>
    createNotificationsService(api).list(cursor),
  );
  const count = unread.data ?? 0;
  const refreshAll = () => {
    setListToken((n) => n + 1);
    bumpUnread();
  };

  const markRead = useApiMutation((api, id: string) => createNotificationsService(api).markRead(id), refreshAll);
  const markAll = useApiMutation((api) => createNotificationsService(api).markAllRead(), refreshAll);

  useEffect(() => {
    if (!open) return;
    const onPointer = (event: MouseEvent) => {
      if (rootRef.current && !rootRef.current.contains(event.target as Node)) setOpen(false);
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") setOpen(false);
    };
    document.addEventListener("mousedown", onPointer);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("mousedown", onPointer);
      document.removeEventListener("keydown", onKey);
    };
  }, [open]);

  const toggle = (event: ReactMouseEvent<HTMLButtonElement>) => {
    event.stopPropagation();
    setOpen((v) => !v);
  };

  return (
    <div className="notif" ref={rootRef}>
      <Button size="small" onClick={toggle} aria-expanded={open} aria-controls={panelId}>
        {t("notif.bell")}
        {count > 0 ? <span className="notif-count" aria-label={t("notif.unreadCount", { count })}>{count}</span> : null}
      </Button>
      {open ? (
        <section id={panelId} className="panel notif-panel" aria-label={t("notif.title")}>
          <header className="panel-head">
            <h2>{t("notif.title")}</h2>
            <span className="count">
              <Button size="small" disabled={count === 0 || markAll.pending} onClick={() => void markAll.run(undefined)}>
                {t("notif.markAll")}
              </Button>
              <Can screen={SCREEN} action="publish">
                {" "}
                <Button size="small" onClick={() => setAnnouncing(true)}>
                  {t("notif.announce")}
                </Button>
              </Can>
            </span>
          </header>
          <div className="panel-body notif-body">
            <ProblemAlert error={list.error ?? markRead.error ?? markAll.error} />
            {list.items && list.items.length === 0 ? <p className="muted">{t("notif.empty")}</p> : null}
            <ul className="notif-list">
              {(list.items ?? []).map((n) => (
                <li key={n.id} className={n.isRead ? "notif-item" : "notif-item is-unread"}>
                  <div className="notif-head">
                    <strong>{n.title}</strong>
                    <span className="muted">{severityLabel(t, n.severity)}</span>
                  </div>
                  <p>{n.body}</p>
                  <div className="notif-head">
                    <span className="muted">{formatDateTime(locale, n.createdAt)}</span>
                    {n.isRead ? (
                      <span className="muted">{t("notif.read")}</span>
                    ) : (
                      <Button size="small" disabled={markRead.pending} onClick={() => void markRead.run(n.id)}>
                        {t("notif.markRead")}
                      </Button>
                    )}
                  </div>
                </li>
              ))}
            </ul>
            <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
          </div>
        </section>
      ) : null}
      {policy.can(SCREEN, "publish") ? (
        <OperationDialog open={announcing} title={t("notif.announce")} onClose={() => setAnnouncing(false)}>
          {announcing ? (
            <AnnounceForm
              onCancel={() => setAnnouncing(false)}
              onDone={() => {
                setAnnouncing(false);
                refreshAll();
              }}
            />
          ) : null}
        </OperationDialog>
      ) : null}
    </div>
  );
}
