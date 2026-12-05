"use client";

import { useState } from "react";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useT } from "@/shared/i18n/I18nProvider";
import { TextField } from "@/shared/ui/form";
import { OperationForm } from "@/shared/ui/OperationForm";
import { createVaultService } from "../api/vaultService";
import { AmountLinesField } from "./AmountLinesField";
import type { AmountLine } from "./amountLines";
import { emptyLine, toDrawerAmounts } from "./amountLines";

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

interface FormProps {
  readonly onCancel: () => void;
  readonly onDone: () => void;
}

/** Dış giriş / dış çıkış / sayım isteği (ana kasa). */
export function ExternalForm({ kind, onCancel, onDone }: FormProps & { kind: "ExternalIn" | "ExternalOut" | "Count" }) {
  const t = useT();
  const [lines, setLines] = useState<AmountLine[]>([emptyLine()]);
  const [note, setNote] = useState("");
  const requestId = useRequestId(JSON.stringify([kind, lines, note]));
  return (
    <OperationForm
      submitLabel={t("vault.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const amounts = toDrawerAmounts(lines);
        if (!amounts || !note.trim()) return null;
        return (api) => createVaultService(api).requestExternal(kind, { requestId, lines: amounts, note: note.trim(), reasonCode });
      }}
    >
      <AmountLinesField lines={lines} onChange={setLines} />
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} required className="span-all" />
    </OperationForm>
  );
}

/** Çekmeceye verme / çekmeceden iade isteği; vardiya varsayılan olarak kendi açık vardiyanızdır. */
export function TransferForm({ kind, defaultShiftId, onCancel, onDone }: FormProps & { kind: "DrawerIssue" | "DrawerReturn"; defaultShiftId: string }) {
  const t = useT();
  const [shiftId, setShiftId] = useState(defaultShiftId);
  const [lines, setLines] = useState<AmountLine[]>([emptyLine()]);
  const [note, setNote] = useState("");
  const requestId = useRequestId(JSON.stringify([kind, shiftId, lines, note]));
  return (
    <OperationForm
      submitLabel={t("vault.request")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const amounts = toDrawerAmounts(lines);
        if (!amounts || !GUID.test(shiftId.trim())) return null;
        return (api) =>
          createVaultService(api).requestTransfer(kind, { requestId, shiftId: shiftId.trim(), lines: amounts, note: note.trim() || null, reasonCode });
      }}
    >
      <TextField label={t("common.shift")} value={shiftId} onChange={(e) => setShiftId(e.target.value)} required className="span-all" />
      <AmountLinesField lines={lines} onChange={setLines} />
      <TextField label={t("common.note")} value={note} onChange={(e) => setNote(e.target.value)} className="span-all" />
    </OperationForm>
  );
}
