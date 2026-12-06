"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { label } from "@/shared/i18n/dynamicLabel";
import { ActionButton } from "@/shared/ui/ActionButton";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createHrService } from "../api/hrService";
import type { BlacklistView, GamingBanView } from "../api/hrService";
import { useBlacklist, useGamingBans, useEmployeeNames } from "../hooks/useHr";
import { SCREEN_BLACKLIST, SCREEN_GAMING_BAN } from "./screens";
import { IDENTITY_DOCUMENT_TYPES } from "./EmployeesPage";
import { EmployeePicker } from "./EmployeePicker";

function BlacklistForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [f, setF] = useState({ documentType: IDENTITY_DOCUMENT_TYPES[1] as string, documentNumber: "", firstName: "", lastName: "", reason: "" });
  const requestId = useRequestId(JSON.stringify(f));
  const set = (k: keyof typeof f) => (e: { target: { value: string } }) => setF({ ...f, [k]: e.target.value });
  return (
    <OperationForm
      submitLabel={t("hr.blacklist.add")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        f.documentNumber.trim() && f.firstName.trim() && f.lastName.trim() && f.reason.trim()
          ? (api) => createHrService(api).addBlacklist({ requestId, documentType: f.documentType, documentNumber: f.documentNumber.trim(), firstName: f.firstName.trim(), lastName: f.lastName.trim(), reason: f.reason.trim(), reasonCode })
          : null
      }
    >
      <SelectField label={t("hr.person.documentType")} value={f.documentType} onChange={set("documentType")} required>
        {IDENTITY_DOCUMENT_TYPES.map((d) => (
          <option key={d} value={d}>{label(t, `hr.doc.${d}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("hr.person.documentNumber")} value={f.documentNumber} onChange={set("documentNumber")} required autoComplete="off" />
      <TextField label={t("hr.person.firstName")} value={f.firstName} onChange={set("firstName")} required />
      <TextField label={t("hr.person.lastName")} value={f.lastName} onChange={set("lastName")} required />
      <TextField label={t("hr.ban.reason")} value={f.reason} onChange={set("reason")} required />
    </OperationForm>
  );
}

function BanEmployeeForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [employeeId, setEmployeeId] = useState("");
  const [reason, setReason] = useState("");
  const requestId = useRequestId(JSON.stringify([employeeId, reason]));
  return (
    <OperationForm
      submitLabel={t("hr.gamingBan.add")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        employeeId.trim() && reason.trim()
          ? (api) => createHrService(api).addGamingBan(employeeId.trim(), { requestId, reason: reason.trim(), reasonCode })
          : null
      }
    >
      <EmployeePicker value={employeeId} onChange={setEmployeeId} required />
      <TextField label={t("hr.ban.reason")} value={reason} onChange={(e) => setReason(e.target.value)} required />
    </OperationForm>
  );
}

function BansContent() {
  const { t, locale } = useI18n();
  const nameOf = useEmployeeNames();
  const [token, setToken] = useState(0);
  const [dialog, setDialog] = useState<"blacklist" | "ban" | null>(null);
  const blacklist = useBlacklist(token);
  const bans = useGamingBans(token);
  const reload = () => setToken((n) => n + 1);
  return (
    <Page title={t("screen.hr.blacklist")}>
      <ProblemAlert error={blacklist.error ?? bans.error} />
      <Section flush title={t("screen.hr.blacklist")} aside={<Can screen={SCREEN_BLACKLIST} action="add"><Button size="small" icon="add" onClick={() => setDialog("blacklist")}>{t("hr.blacklist.add")}</Button></Can>}>
        <DataGrid<BlacklistView>
          label={t("screen.hr.blacklist")}
          rows={blacklist.items}
          loading={blacklist.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "name", header: t("hr.person.name"), cell: (x) => `${x.firstName} ${x.lastName}` },
            { key: "doc", header: t("hr.person.documentNumber"), cell: (x) => x.maskedDocumentNumber },
            { key: "reason", header: t("hr.ban.reason"), className: "wrap", cell: (x) => x.reason },
            { key: "at", header: t("common.time"), cell: (x) => formatDate(locale, x.addedAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => (
                <Can screen={SCREEN_BLACKLIST} action="remove">
                  <ActionButton label={t("common.remove")} call={(rc) => (api) => createHrService(api).removeBlacklist(x.id, rc)} onDone={reload} />
                </Can>
              ),
            },
          ]}
        />
        <LoadMore show={blacklist.hasMore} pending={blacklist.loadingMore} onClick={() => void blacklist.loadMore()} />
      </Section>
      <Section flush title={t("screen.hr.gaming_ban")} aside={<Can screen={SCREEN_GAMING_BAN} action="add"><Button size="small" icon="add" onClick={() => setDialog("ban")}>{t("hr.gamingBan.add")}</Button></Can>}>
        <DataGrid<GamingBanView>
          label={t("screen.hr.gaming_ban")}
          rows={bans.items}
          loading={bans.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "emp", header: t("hr.employee.pick"), cell: (x) => nameOf(x.employeeId) },
            { key: "reason", header: t("hr.ban.reason"), className: "wrap", cell: (x) => x.reason },
            { key: "at", header: t("common.time"), cell: (x) => formatDate(locale, x.addedAt) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => (
                <Can screen={SCREEN_GAMING_BAN} action="remove">
                  <ActionButton label={t("common.remove")} call={(rc) => (api) => createHrService(api).removeGamingBan(x.id, rc)} onDone={reload} />
                </Can>
              ),
            },
          ]}
        />
        <LoadMore show={bans.hasMore} pending={bans.loadingMore} onClick={() => void bans.loadMore()} />
      </Section>
      <OperationDialog open={dialog === "blacklist"} title={t("hr.blacklist.add")} onClose={() => setDialog(null)}>
        <BlacklistForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); reload(); }} />
      </OperationDialog>
      <OperationDialog open={dialog === "ban"} title={t("hr.gamingBan.add")} onClose={() => setDialog(null)}>
        <BanEmployeeForm onCancel={() => setDialog(null)} onDone={() => { setDialog(null); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function BansPage() {
  return (
    <ScreenGuard screen={SCREEN_BLACKLIST}>
      <BansContent />
    </ScreenGuard>
  );
}
