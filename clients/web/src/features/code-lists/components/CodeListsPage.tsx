"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/tr";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createCodeListsService } from "../api/codeListsService";
import type { CodeListEntry } from "../api/codeListsService";
import { normalizeCode, parseSortOrder } from "../api/codeListsRules";
import { SCREEN_CODE_LISTS } from "../screens";

type Dialog =
  | { readonly kind: "define" }
  | { readonly kind: "edit"; readonly entry: CodeListEntry }
  | { readonly kind: "active"; readonly entry: CodeListEntry; readonly active: boolean }
  | null;

const LIST_KEY: Readonly<Record<string, MessageKey>> = {
  REASON_CODE: "codeLists.name.REASON_CODE",
  PAYMENT_METHOD: "codeLists.name.PAYMENT_METHOD",
  DOCUMENT_TYPE: "codeLists.name.DOCUMENT_TYPE",
  VOID_REASON: "codeLists.name.VOID_REASON",
  INCIDENT_TYPE: "codeLists.name.INCIDENT_TYPE",
};

/** Tanım formu: kod yalnız yeni kayıtta girilir; düzenlemede değiştirilemez. */
function EntryForm({ list, entry, onCancel, onDone }: { list: string; entry: CodeListEntry | null; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [code, setCode] = useState(entry?.code ?? "");
  const [nameTr, setNameTr] = useState(entry?.nameTr ?? "");
  const [nameEn, setNameEn] = useState(entry?.nameEn ?? "");
  const [sort, setSort] = useState(entry ? String(entry.sortOrder) : "0");
  return (
    <OperationForm
      submitLabel={entry ? t("codeLists.edit.submit") : t("codeLists.define.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const order = parseSortOrder(sort);
        const name1 = nameTr.trim();
        const name2 = nameEn.trim();
        if (order === null || !name1 || !name2) return null;
        const fields = { nameTr: name1, nameEn: name2, sortOrder: order };
        if (entry) return (api) => createCodeListsService(api).edit(list, entry.code, fields, reasonCode);
        const normalized = normalizeCode(code);
        if (normalized === null) return null;
        return (api) => createCodeListsService(api).define(list, normalized, fields, reasonCode);
      }}
    >
      {entry ? (
        <TextField label={t("codeLists.edit.code")} value={entry.code} readOnly />
      ) : (
        <TextField label={t("codeLists.define.code")} required value={code} onChange={(e) => setCode(e.target.value.toUpperCase())} autoComplete="off" />
      )}
      {entry ? null : <p className="hint span-all">{t("codeLists.define.codeHint")}</p>}
      <TextField label={t("codeLists.col.nameTr")} required value={nameTr} onChange={(e) => setNameTr(e.target.value)} />
      <TextField label={t("codeLists.col.nameEn")} required value={nameEn} onChange={(e) => setNameEn(e.target.value)} />
      <TextField label={t("codeLists.col.sort")} required inputMode="numeric" value={sort} onChange={(e) => setSort(e.target.value)} />
    </OperationForm>
  );
}

function StatusForm({ entry, active, onCancel, onDone }: { entry: CodeListEntry; active: boolean; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  return (
    <OperationForm
      submitLabel={active ? t("codeLists.activate.submit") : t("codeLists.deactivate.submit")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (api) => createCodeListsService(api).setActive(entry.list, entry.code, active, reasonCode)}
    >
      <p className="span-all">
        {entry.code} · {entry.nameTr} / {entry.nameEn}
      </p>
      <p className="hint span-all">{t(active ? "codeLists.activate.hint" : "codeLists.deactivate.hint")}</p>
    </OperationForm>
  );
}

function CodeListsContent() {
  const { t } = useI18n();
  const [list, setList] = useState("");
  const [includeInactive, setIncludeInactive] = useState(false);
  const [dialog, setDialog] = useState<Dialog>(null);
  const names = useApiQuery("configuration/code-lists", (api) => createCodeListsService(api).lists());
  const selected = list || names.data?.[0] || "";
  const entries = useApiQuery(selected ? `configuration/code-lists/${selected}#${includeInactive}` : null, (api) =>
    createCodeListsService(api).entries(selected, includeInactive),
  );
  const close = () => setDialog(null);
  const done = () => {
    close();
    entries.reload();
  };
  const listName = (code: string) => (LIST_KEY[code] ? t(LIST_KEY[code]) : code);

  return (
    <Page
      title={t("codeLists.title")}
      meta={entries.data ? t("common.records", { count: entries.data.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_CODE_LISTS} action="define">
            <Button icon="add" disabled={!selected} onClick={() => setDialog({ kind: "define" })}>
              {t("codeLists.add")}
            </Button>
          </Can>
          <Button icon="refresh" onClick={() => entries.reload()}>{t("common.refresh")}</Button>
        </>
      }
    >
      <p className="hint">{t("codeLists.hint")}</p>
      <ProblemAlert error={names.error ?? entries.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("codeLists.list")} value={selected} onChange={(e) => setList(e.target.value)}>
            {(names.data ?? []).map((n) => (
              <option key={n} value={n}>
                {listName(n)}
              </option>
            ))}
          </SelectField>
          <label className="field">
            <span>{t("codeLists.includeInactive")}</span>
            <input type="checkbox" checked={includeInactive} onChange={(e) => setIncludeInactive(e.target.checked)} />
          </label>
        </div>
        <DataGrid<CodeListEntry>
          label={listName(selected)}
          rows={entries.data}
          loading={entries.loading}
          rowKey={(e) => e.code}
          rowClassName={(e) => (e.isActive ? undefined : "muted")}
          columns={[
            { key: "code", header: t("codeLists.col.code"), cell: (e) => e.code },
            { key: "nameTr", header: t("codeLists.col.nameTr"), cell: (e) => e.nameTr },
            { key: "nameEn", header: t("codeLists.col.nameEn"), cell: (e) => e.nameEn },
            { key: "sort", header: t("codeLists.col.sort"), align: "end", cell: (e) => String(e.sortOrder) },
            { key: "state", header: t("codeLists.col.state"), cell: (e) => <Badge tone={e.isActive ? "success" : "neutral"}>{e.isActive ? t("codeLists.active") : t("codeLists.inactive")}</Badge> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (e) => (
                <>
                  <Can screen={SCREEN_CODE_LISTS} action="edit">
                    <Button size="small" onClick={() => setDialog({ kind: "edit", entry: e })}>{t("codeLists.edit")}</Button>
                  </Can>
                  <Can screen={SCREEN_CODE_LISTS} action="deactivate">
                    <Button size="small" onClick={() => setDialog({ kind: "active", entry: e, active: !e.isActive })}>
                      {e.isActive ? t("codeLists.deactivate") : t("codeLists.activate")}
                    </Button>
                  </Can>
                </>
              ),
            },
          ]}
        />
      </Section>

      <OperationDialog
        open={dialog !== null}
        title={dialogTitle(dialog, t)}
        onClose={close}
      >
        {dialog?.kind === "define" ? <EntryForm list={selected} entry={null} onCancel={close} onDone={done} /> : null}
        {dialog?.kind === "edit" ? <EntryForm list={selected} entry={dialog.entry} onCancel={close} onDone={done} /> : null}
        {dialog?.kind === "active" ? <StatusForm entry={dialog.entry} active={dialog.active} onCancel={close} onDone={done} /> : null}
      </OperationDialog>
    </Page>
  );
}

function dialogTitle(dialog: Dialog, t: ReturnType<typeof useI18n>["t"]): string {
  if (!dialog) return "";
  switch (dialog.kind) {
    case "define":
      return t("codeLists.define.title");
    case "edit":
      return t("codeLists.edit.title");
    case "active":
      return dialog.active ? t("codeLists.activate.title") : t("codeLists.deactivate.title");
  }
}

export function CodeListsPage() {
  return (
    <ScreenGuard screen={SCREEN_CODE_LISTS}>
      <CodeListsContent />
    </ScreenGuard>
  );
}
