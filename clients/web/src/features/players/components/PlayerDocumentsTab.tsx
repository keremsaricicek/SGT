"use client";

import { useState } from "react";
import type { ChangeEvent } from "react";
import { Can, useAccess } from "@/shared/access/AccessProvider";
import { useApi } from "@/shared/api/ApiProvider";
import { formatDateTime, formatInteger } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ReasonBar, useReasonCode } from "@/shared/ui/ActionForm";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { FormSuccess, SelectField } from "@/shared/ui/form";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import type { PlayerDocument } from "../api/types";
import { DOCUMENT_KINDS } from "../api/types";
import { createPlayerHistoryService, fileToBase64 } from "../api/playerHistoryService";
import { usePlayerDocuments } from "../hooks/usePlayerHistory";
import { SCREEN_DOCUMENTS } from "./screens";

function UploadForm({ playerId, onCancel, onDone }: { playerId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [kind, setKind] = useState<string>(DOCUMENT_KINDS[0] ?? "Identity");
  const [file, setFile] = useState<File | null>(null);
  const [content, setContent] = useState<string | null>(null);
  const pick = async (e: ChangeEvent<HTMLInputElement>) => {
    const chosen = e.target.files?.[0] ?? null;
    setFile(chosen);
    setContent(chosen ? await fileToBase64(chosen) : null);
  };
  return (
    <OperationForm
      submitLabel={t("players.documents.upload")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        if (!file || !content) return null;
        return (api) =>
          createPlayerHistoryService(api).upload(playerId, {
            kind: kind as "Identity",
            fileName: file.name,
            contentType: file.type || "application/octet-stream",
            contentBase64: content,
            reasonCode,
          });
      }}
    >
      <SelectField label={t("common.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {DOCUMENT_KINDS.map((k) => (
          <option key={k} value={k}>
            {t(`players.documents.kind.${k}`)}
          </option>
        ))}
      </SelectField>
      <label className="field is-required">
        <span>{t("players.documents.file")}</span>
        <input type="file" onChange={(e) => void pick(e)} required />
      </label>
    </OperationForm>
  );
}

/** Oyuncu belgeleri (Spec 021): liste, yükleme penceresi, gerekçeli indirme ve arşivleme. */
export function PlayerDocumentsTab({ playerId }: { playerId: string }) {
  const { t, locale } = useI18n();
  const { policy } = useAccess();
  const runner = useApi();
  const [token, setToken] = useState(0);
  const [uploading, setUploading] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(undefined);
  const [saved, setSaved] = useState(false);
  const reason = useReasonCode();
  const documents = usePlayerDocuments(playerId, token);
  const canDownload = policy.can(SCREEN_DOCUMENTS, "download");
  const canArchive = policy.can(SCREEN_DOCUMENTS, "archive");

  const act = async (document: PlayerDocument, action: "download" | "archive") => {
    const reasonCode = reason.take();
    if (!reasonCode) return;
    setBusy(true);
    setError(undefined);
    setSaved(false);
    try {
      if (action === "archive") {
        await runner.run((api) => createPlayerHistoryService(api).archive(playerId, document.documentId, reasonCode));
        setToken((n) => n + 1);
      } else {
        const blob = await runner.run((api) => createPlayerHistoryService(api).download(playerId, document.documentId, reasonCode));
        const url = URL.createObjectURL(blob);
        const link = window.document.createElement("a");
        link.href = url;
        link.download = document.fileName;
        link.click();
        URL.revokeObjectURL(url);
      }
      setSaved(true);
    } catch (e: unknown) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      {canDownload || canArchive ? <ReasonBar reason={reason} /> : null}
      <div className="panel-messages">
        <ProblemAlert error={error ?? documents.error} />
        <FormSuccess show={saved && !busy} />
      </div>
      <DataGrid<PlayerDocument>
        label={t("players.documents.title")}
        rows={documents.data}
        loading={documents.loading}
        rowKey={(d) => d.documentId}
        columns={[
          { key: "kind", header: t("common.kind"), cell: (d) => (d.kind === "Identity" || d.kind === "ProofOfAddress" || d.kind === "SourceOfFunds" || d.kind === "Other" ? t(`players.documents.kind.${d.kind}`) : d.kind) },
          { key: "file", header: t("players.documents.file"), cell: (d) => d.fileName },
          { key: "size", header: t("players.documents.size"), align: "end", cell: (d) => formatInteger(locale, d.sizeBytes) },
          { key: "at", header: t("players.documents.uploadedAt"), cell: (d) => formatDateTime(locale, d.uploadedAt) },
          {
            key: "actions",
            header: <span className="visually-hidden">{t("common.operations")}</span>,
            className: "actions",
            cell: (d) => (
              <>
                {canDownload ? <Button size="small" disabled={busy} onClick={() => void act(d, "download")}>{t("action.download")}</Button> : null}
                {canArchive ? <Button size="small" variant="danger" disabled={busy} onClick={() => void act(d, "archive")}>{t("action.archive")}</Button> : null}
              </>
            ),
          },
        ]}
      />
      <Can screen={SCREEN_DOCUMENTS} action="upload">
        <div className="subform">
          <Button icon="add" onClick={() => setUploading(true)}>{t("players.documents.upload")}</Button>
        </div>
      </Can>
      <OperationDialog open={uploading} title={t("players.documents.upload")} onClose={() => setUploading(false)}>
        {uploading ? (
          <UploadForm
            playerId={playerId}
            onCancel={() => setUploading(false)}
            onDone={() => {
              setUploading(false);
              setToken((n) => n + 1);
            }}
          />
        ) : null}
      </OperationDialog>
    </>
  );
}
