"use client";

import { useState } from "react";
import type { ReactNode } from "react";
import type { SgtApi } from "@/shared/api/client";
import { useApiMutation } from "@/shared/hooks/useApiMutation";
import { useT } from "@/shared/i18n/I18nProvider";
import { ActionForm } from "./ActionForm";
import { Button } from "./Button";
import { Dialog } from "./Dialog";

export type ApiCall = (api: SgtApi) => Promise<unknown>;

interface OperationFormProps {
  readonly submitLabel: string;
  readonly onCancel: () => void;
  /** İşlem başarılı olunca (pencereyi kapat, listeyi yenile); API sonucu (varsa) verilir. */
  readonly onDone: (result?: unknown) => void;
  /** Alanlardan API çağrısını kurar; alanlar geçersizse null döner ve uyarı gösterilir. */
  readonly build: (reasonCode: string) => ApiCall | null;
  readonly children?: ReactNode;
  readonly defaultReasonCode?: string;
}

/** Tek işlemlik form: alanlar + zorunlu gerekçe kodu + Vazgeç; her gönderim ayrı bir kullanıcı eylemidir (yeni correlation id). */
export function OperationForm({ submitLabel, onCancel, onDone, build, children, defaultReasonCode }: OperationFormProps) {
  const t = useT();
  const [invalid, setInvalid] = useState(false);
  const mutation = useApiMutation((api, call: ApiCall) => call(api), (result) => onDone(result));
  return (
    <>
      <ActionForm
        submitLabel={submitLabel}
        defaultReasonCode={defaultReasonCode}
        secondary={<Button onClick={onCancel}>{t("common.cancel")}</Button>}
        pending={mutation.pending}
        error={mutation.error}
        succeeded={mutation.succeeded}
        onSubmit={(reasonCode) => {
          const call = build(reasonCode);
          setInvalid(call === null);
          if (call) void mutation.run(call);
        }}
      >
        {children}
      </ActionForm>
      {invalid ? <p className="field-error">{t("common.invalidInput")}</p> : null}
    </>
  );
}

interface OperationDialogProps {
  readonly open: boolean;
  readonly title: string;
  readonly onClose: () => void;
  readonly children: ReactNode;
}

/** Her işlem kendi penceresinde açılır (Spec 013 KK5); pencere kapanınca alanlar sıfırlanır. */
export function OperationDialog({ open, title, onClose, children }: OperationDialogProps) {
  return (
    <Dialog open={open} title={title} onClose={onClose}>
      {children}
    </Dialog>
  );
}
