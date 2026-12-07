"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { formatDate } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { label } from "@/shared/i18n/dynamicLabel";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHrService } from "../api/hrService";
import type { ContractView, CredentialView, EmployeeDocumentView } from "../api/hrService";
import { useEmployee, useEmployeeFile } from "../hooks/useHr";
import { SCREEN_DOCUMENTS, SCREEN_EMPLOYEES } from "./screens";
import { EmployeeCardSection } from "./EmployeeCardSection";

export const DOCUMENT_KINDS = ["Identity", "Contract", "WorkPermit", "Certificate", "Other"] as const;
export const ALLOWED_UPLOAD_TYPES = ["application/pdf", "image/png", "image/jpeg"] as const;

/** Dosyayı base64 olarak okur (yükleme gövdesi); yalnızca seçilen dosya okunur. */
export function readAsBase64(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => {
      const result = typeof reader.result === "string" ? reader.result : "";
      const comma = result.indexOf(",");
      resolve(comma >= 0 ? result.slice(comma + 1) : result);
    };
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(file);
  });
}

function UploadForm({ employeeId, onCancel, onDone }: { employeeId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [kind, setKind] = useState<string>(DOCUMENT_KINDS[0]);
  const [file, setFile] = useState<File | null>(null);
  const [fileError, setFileError] = useState(false);
  return (
    <OperationForm
      submitLabel={t("hr.document.upload")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        if (!file || !(ALLOWED_UPLOAD_TYPES as readonly string[]).includes(file.type)) {
          setFileError(true);
          return null;
        }
        const selected = file;
        return async (api) => {
          const contentBase64 = await readAsBase64(selected);
          await createHrService(api).uploadDocument(employeeId, { kind, fileName: selected.name, contentType: selected.type, contentBase64, reasonCode });
        };
      }}
    >
      <SelectField label={t("hr.document.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {DOCUMENT_KINDS.map((k) => (
          <option key={k} value={k}>{label(t, `hr.document.kind.${k}`)}</option>
        ))}
      </SelectField>
      <label className="field is-required">
        <span>{t("hr.document.file")}</span>
        <input type="file" accept=".pdf,.png,.jpg,.jpeg" onChange={(e) => { setFile(e.target.files?.[0] ?? null); setFileError(false); }} />
      </label>
      {fileError ? <p className="field-error">{t("hr.document.badType")}</p> : null}
    </OperationForm>
  );
}

function FileLists({ employeeId, contracts, credentials, documents, reload }: { employeeId: string; contracts: ContractView[]; credentials: CredentialView[]; documents: EmployeeDocumentView[]; reload: () => void }) {
  const { t, locale } = useI18n();
  const [uploadOpen, setUploadOpen] = useState(false);
  return (
    <>
      <Section title={t("hr.documents")} aside={<Can screen={SCREEN_DOCUMENTS} action="upload"><Button size="small" icon="add" onClick={() => setUploadOpen(true)}>{t("hr.document.upload")}</Button></Can>} flush>
        <DataGrid<EmployeeDocumentView>
          label={t("hr.documents")}
          rows={documents}
          rowKey={(x) => x.documentId}
          columns={[
            { key: "kind", header: t("hr.document.kind"), cell: (x) => label(t, `hr.document.kind.${x.kind}`) },
            { key: "file", header: t("hr.document.file"), cell: (x) => x.fileName },
            { key: "size", header: t("hr.document.size"), align: "end", cell: (x) => `${Math.ceil(Number(x.sizeBytes) / 1024)} KB` },
            { key: "at", header: t("hr.document.uploadedAt"), cell: (x) => formatDate(locale, x.uploadedAt) },
          ]}
        />
      </Section>
      <Section title={t("hr.contracts")} flush>
        <DataGrid<ContractView>
          label={t("hr.contracts")}
          rows={contracts}
          rowKey={(x) => x.id}
          columns={[
            { key: "pos", header: t("hr.contract.position"), cell: (x) => x.position },
            { key: "dep", header: t("hr.contract.department"), cell: (x) => x.department },
            { key: "kind", header: t("hr.contract.kind"), cell: (x) => label(t, `hr.contract.kind.${x.kind}`) },
            { key: "start", header: t("common.from"), cell: (x) => formatDate(locale, x.startDate) },
            { key: "end", header: t("common.to"), cell: (x) => formatDate(locale, x.endDate) },
            { key: "gross", header: t("hr.contract.monthlyGross"), align: "end", cell: (x) => `${x.currency} ${x.monthlyGross}` },
          ]}
        />
      </Section>
      <Section title={t("hr.credentials")} flush>
        <DataGrid<CredentialView>
          label={t("hr.credentials")}
          rows={credentials}
          rowKey={(x) => x.id}
          columns={[
            { key: "kind", header: t("hr.credential.kind"), cell: (x) => label(t, `hr.credential.kind.${x.kind}`) },
            { key: "label", header: t("common.name"), cell: (x) => x.label },
            { key: "exp", header: t("hr.credential.expiresOn"), cell: (x) => formatDate(locale, x.expiresOn) },
          ]}
        />
      </Section>
      <OperationDialog open={uploadOpen} title={t("hr.document.upload")} onClose={() => setUploadOpen(false)}>
        <UploadForm employeeId={employeeId} onCancel={() => setUploadOpen(false)} onDone={() => { setUploadOpen(false); reload(); }} />
      </OperationDialog>
    </>
  );
}

function TerminateForm({ employeeId, onCancel, onDone }: { employeeId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [date, setDate] = useState("");
  return (
    <OperationForm
      submitLabel={t("hr.employee.terminate")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (date ? (api) => createHrService(api).terminate(employeeId, date, reasonCode) : null)}
    >
      <TextField label={t("hr.employee.terminationDate")} type="date" value={date} onChange={(e) => setDate(e.target.value)} required />
    </OperationForm>
  );
}

function DetailContent({ employeeId }: { employeeId: string }) {
  const { t, locale } = useI18n();
  const employee = useEmployee(employeeId);
  const [token, setToken] = useState(0);
  const [terminateOpen, setTerminateOpen] = useState(false);
  const files = useEmployeeFile(employeeId, token);
  const reload = () => setToken((n) => n + 1);
  const e = employee.data;
  return (
    <Page
      title={e ? `${e.firstName} ${e.lastName}` : t("screen.hr.employees")}
      meta={e ? <StatusBadge status={e.status} /> : null}
      actions={
        e && e.status === "Active" ? (
          <Can screen={SCREEN_EMPLOYEES} action="terminate">
            <Button size="small" variant="danger" onClick={() => setTerminateOpen(true)}>{t("hr.employee.terminate")}</Button>
          </Can>
        ) : null
      }
    >
      <ProblemAlert error={employee.error ?? files.error} />
      {e ? (
        <>
          <Section title={t("hr.employee.details")}>
            <dl className="props">
              <div><dt>{t("hr.employee.number")}</dt><dd>{e.number}</dd></div>
              <div><dt>{t("hr.person.birthDate")}</dt><dd>{formatDate(locale, e.birthDate)}</dd></div>
              <div><dt>{t("hr.person.nationality")}</dt><dd>{e.nationality}</dd></div>
              <div><dt>{t("hr.person.documentNumber")}</dt><dd>{e.maskedDocumentNumber}</dd></div>
              <div><dt>{t("hr.employee.hireDate")}</dt><dd>{formatDate(locale, e.hireDate)}</dd></div>
              <div><dt>{t("hr.employee.terminationDate")}</dt><dd>{formatDate(locale, e.terminationDate)}</dd></div>
            </dl>
          </Section>
          <EmployeeCardSection employeeId={employeeId} onChanged={() => { employee.reload(); reload(); }} />
          {files.data ? (
            <FileLists employeeId={employeeId} contracts={files.data.contracts} credentials={files.data.credentials} documents={files.data.documents} reload={reload} />
          ) : null}
          <OperationDialog open={terminateOpen} title={t("hr.employee.terminate")} onClose={() => setTerminateOpen(false)}>
            <TerminateForm
              employeeId={employeeId}
              onCancel={() => setTerminateOpen(false)}
              onDone={() => { setTerminateOpen(false); employee.reload(); reload(); }}
            />
          </OperationDialog>
        </>
      ) : null}
    </Page>
  );
}

export function EmployeeDetailPage({ employeeId }: { employeeId: string }) {
  return (
    <ScreenGuard screen={SCREEN_EMPLOYEES}>
      <DetailContent employeeId={employeeId} />
    </ScreenGuard>
  );
}
