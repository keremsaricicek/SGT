"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDateTime } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { Terminal, TerminalRegistration } from "../api/devicesService";
import { TERMINAL_KINDS, createDevicesService } from "../api/devicesService";
import { useTerminals } from "../hooks/useDevices";

const SCREEN = "live.devices";

interface Secret {
  readonly code: string;
  readonly deviceKey: string;
}

type Active = { kind: "register" } | { kind: "rotate"; terminal: Terminal } | { kind: "revoke"; terminal: Terminal } | null;

/** Cihaz sırrı yalnızca bu pencerede, bellekte tutulur; pencere kapanınca silinir (yeniden gösterilemez). */
function SecretDialog({ secret, onClose }: { secret: Secret | null; onClose: () => void }) {
  const { t } = useI18n();
  const [copied, setCopied] = useState(false);
  const close = () => {
    setCopied(false);
    onClose();
  };
  return (
    <OperationDialog open={secret !== null} title={t("devices.secretTitle")} onClose={close}>
      {secret ? (
        <div className="action-form">
          <p className="info-note warn" role="alert">{t("devices.secretWarning")}</p>
          <p>{t("devices.code")}: <strong>{secret.code}</strong></p>
          <div className="secret-box">
            <code aria-label={t("devices.secretLabel")}>{secret.deviceKey}</code>
            <Button
              icon="document"
              onClick={() => {
                void navigator.clipboard?.writeText(secret.deviceKey).then(() => setCopied(true), () => setCopied(false));
              }}
            >
              {copied ? t("devices.copied") : t("devices.copy")}
            </Button>
          </div>
          <div className="form-actions">
            <Button variant="primary" onClick={close}>{t("devices.savedIt")}</Button>
          </div>
        </div>
      ) : null}
    </OperationDialog>
  );
}

function RegisterForm({ onCancel, onDone }: { onCancel: () => void; onDone: (result: TerminalRegistration, code: string) => void }) {
  const { t } = useI18n();
  const [code, setCode] = useState("");
  const [kind, setKind] = useState<string>("Tablet");
  return (
    <OperationForm
      submitLabel={t("devices.register")}
      onCancel={onCancel}
      onDone={(result) => onDone(result as TerminalRegistration, code.trim())}
      build={(reasonCode) => (code.trim() ? (api) => createDevicesService(api).register(code.trim(), kind, reasonCode) : null)}
    >
      <TextField label={t("devices.code")} value={code} onChange={(e) => setCode(e.target.value)} required maxLength={32} autoComplete="off" />
      <SelectField label={t("common.kind")} value={kind} onChange={(e) => setKind(e.target.value)}>
        {TERMINAL_KINDS.map((k) => <option key={k} value={k}>{t(`devices.kind.${k}`)}</option>)}
      </SelectField>
    </OperationForm>
  );
}

function DevicesContent() {
  const { t, locale } = useI18n();
  const [token, setToken] = useState(0);
  const [active, setActive] = useState<Active>(null);
  const [secret, setSecret] = useState<Secret | null>(null);
  const terminals = useTerminals(token);
  const close = () => setActive(null);
  const refresh = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("devices.title")}
      actions={
        <>
          <Can screen={SCREEN} action="register">
            <Button icon="add" onClick={() => setActive({ kind: "register" })}>{t("devices.register")}</Button>
          </Can>
          <Button icon="refresh" onClick={refresh}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={terminals.error} />
      <p className="info-note">{t("devices.hint")}</p>
      <Section flush>
        <DataGrid<Terminal>
          label={t("devices.title")}
          rows={terminals.data}
          loading={terminals.loading}
          rowKey={(x) => x.terminalId}
          columns={[
            { key: "code", header: t("devices.code"), cell: (x) => <strong>{x.code}</strong> },
            { key: "kind", header: t("common.kind"), cell: (x) => t(`devices.kind.${x.kind as "Tablet"}`) },
            { key: "state", header: t("common.status"), cell: (x) => <Badge tone={x.isActive ? "success" : "danger"}>{x.isActive ? t("devices.active") : t("devices.revoked")}</Badge> },
            { key: "at", header: t("devices.registeredAt"), cell: (x) => formatDateTime(locale, x.registeredAt) },
            { key: "rev", header: t("devices.revokedAt"), cell: (x) => (x.revokedAt ? formatDateTime(locale, x.revokedAt) : "—") },
            {
              key: "act",
              header: "",
              cell: (x) =>
                x.isActive ? (
                  <span className="row-actions">
                    <Can screen={SCREEN} action="rotate">
                      <Button size="small" onClick={() => setActive({ kind: "rotate", terminal: x })}>{t("devices.rotate")}</Button>
                    </Can>
                    <Can screen={SCREEN} action="revoke">
                      <Button size="small" variant="danger" onClick={() => setActive({ kind: "revoke", terminal: x })}>{t("devices.revoke")}</Button>
                    </Can>
                  </span>
                ) : null,
            },
          ]}
        />
      </Section>
      <OperationDialog
        open={active !== null}
        title={active?.kind === "register" ? t("devices.register") : active?.kind === "rotate" ? t("devices.rotate") : t("devices.revoke")}
        onClose={close}
      >
        {active?.kind === "register" ? (
          <RegisterForm
            onCancel={close}
            onDone={(result, code) => {
              close();
              setSecret({ code, deviceKey: result.deviceKey });
              refresh();
            }}
          />
        ) : null}
        {active?.kind === "rotate" ? (
          <OperationForm
            submitLabel={t("devices.rotate")}
            onCancel={close}
            onDone={(result) => {
              const code = active.terminal.code;
              close();
              setSecret({ code, deviceKey: (result as TerminalRegistration).deviceKey });
              refresh();
            }}
            build={(reasonCode) => (api) => createDevicesService(api).rotateKey(active.terminal.terminalId, reasonCode)}
          >
            <p className="info-note warn span-all">{t("devices.rotateWarning", { code: active.terminal.code })}</p>
          </OperationForm>
        ) : null}
        {active?.kind === "revoke" ? (
          <OperationForm
            submitLabel={t("devices.revoke")}
            onCancel={close}
            onDone={() => {
              close();
              refresh();
            }}
            build={(reasonCode) => (api) => createDevicesService(api).revoke(active.terminal.terminalId, reasonCode)}
          >
            <p className="info-note warn span-all">{t("devices.revokeWarning", { code: active.terminal.code })}</p>
          </OperationForm>
        ) : null}
      </OperationDialog>
      <SecretDialog secret={secret} onClose={() => setSecret(null)} />
    </Page>
  );
}

export function DevicesPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <DevicesContent />
    </ScreenGuard>
  );
}
