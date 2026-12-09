"use client";

import { useState } from "react";
import { newRequestId } from "@/shared/format/decimal";
import { localInputToIso } from "@/shared/format/format";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { DecisionForm } from "@/shared/ui/DecisionForm";
import { SelectField, TextAreaField, TextField } from "@/shared/ui/form";
import { OperationForm } from "@/shared/ui/OperationForm";
import { createSurveillanceService, INCIDENT_CATEGORIES, INCIDENT_SEVERITIES } from "../api/surveillanceService";

/** Yerel saat biçiminde (datetime-local) şimdi; kullanıcı değiştirebilir. */
function localNowInput(): string {
  const now = new Date(Date.now() - new Date().getTimezoneOffset() * 60_000);
  return now.toISOString().slice(0, 16);
}

const optional = (value: string): string | null => (value.trim() ? value.trim() : null);

/** Yeni olay. Kimlik (idempotency) form açılınca bir kez üretilir; aynı gönderim tekrarlanırsa sunucu çift kayıt açmaz. */
export function OpenIncidentForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [incidentId] = useState(() => newRequestId());
  const [title, setTitle] = useState("");
  const [category, setCategory] = useState<string>(INCIDENT_CATEGORIES[0]);
  const [severity, setSeverity] = useState<string>("Medium");
  const [location, setLocation] = useState("");
  const [cameraRef, setCameraRef] = useState("");
  const [playerNumber, setPlayerNumber] = useState("");
  const [description, setDescription] = useState("");
  const [occurredAt, setOccurredAt] = useState(localNowInput);

  return (
    <OperationForm
      submitLabel={t("surv.open")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const iso = localInputToIso(occurredAt);
        if (!title.trim() || !location.trim() || !description.trim() || !iso) return null;
        return (api) =>
          createSurveillanceService(api).open({
            incidentId,
            title: title.trim(),
            category,
            severity,
            location: location.trim(),
            cameraRef: optional(cameraRef),
            playerNumber: optional(playerNumber),
            description: description.trim(),
            occurredAt: iso,
            reasonCode,
          });
      }}
    >
      <p className="info-note span-all">{t("surv.hint.open")}</p>
      <TextField label={t("surv.field.title")} value={title} onChange={(e) => setTitle(e.target.value)} required />
      <SelectField label={t("surv.field.category")} value={category} onChange={(e) => setCategory(e.target.value)} required>
        {INCIDENT_CATEGORIES.map((c) => (
          <option key={c} value={c}>{t(`surv.category.${c}`)}</option>
        ))}
      </SelectField>
      <SelectField label={t("surv.field.severity")} value={severity} onChange={(e) => setSeverity(e.target.value)} required>
        {INCIDENT_SEVERITIES.map((s) => (
          <option key={s} value={s}>{t(`surv.severity.${s}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("surv.field.occurredAt")} type="datetime-local" value={occurredAt} onChange={(e) => setOccurredAt(e.target.value)} required />
      <TextField label={t("surv.field.location")} value={location} onChange={(e) => setLocation(e.target.value)} required />
      <TextField label={t("surv.field.camera")} value={cameraRef} onChange={(e) => setCameraRef(e.target.value)} />
      <TextField label={t("surv.field.player")} value={playerNumber} onChange={(e) => setPlayerNumber(e.target.value)} />
      <TextAreaField label={t("surv.field.description")} className="span-all" value={description} onChange={(e) => setDescription(e.target.value)} required />
    </OperationForm>
  );
}

/** Kanıt notu. Not kimliği form açılınca bir kez üretilir. */
export function NoteForm({ incidentId, onCancel, onDone }: { incidentId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [noteId] = useState(() => newRequestId());
  const [text, setText] = useState("");
  return (
    <OperationForm
      submitLabel={t("surv.action.note")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => (text.trim() ? (api) => createSurveillanceService(api).addNote(incidentId, noteId, text.trim(), reasonCode) : null)}
    >
      <p className="info-note span-all">{t("surv.hint.note")}</p>
      <TextAreaField label={t("surv.field.note")} className="span-all" value={text} onChange={(e) => setText(e.target.value)} required />
    </OperationForm>
  );
}

/** Kapatma talebi: çözüm metni. Talebi isteyen kişi, kararı başka bir yetkili verir. */
export function CloseRequestForm({ incidentId, onCancel, onDone }: { incidentId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [resolution, setResolution] = useState("");
  return (
    <OperationForm
      submitLabel={t("surv.action.requestClose")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        resolution.trim() ? (api) => createSurveillanceService(api).requestClose(incidentId, resolution.trim(), reasonCode) : null
      }
    >
      <p className="info-note span-all">{t("surv.hint.close")}</p>
      <TextAreaField label={t("surv.field.resolution")} className="span-all" value={resolution} onChange={(e) => setResolution(e.target.value)} required />
    </OperationForm>
  );
}

/** Dört göz kapatma kararı. Talebi isteyen kişi bu formu görmez (sayfa katmanı gizler). */
export function CloseDecisionForm({ incidentId, onCancel, onDone }: { incidentId: string; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  return (
    <DecisionForm
      onCancel={onCancel}
      onDone={onDone}
      decide={(approve, reasonCode) => (api) => createSurveillanceService(api).decideClose(incidentId, approve, reasonCode)}
    >
      <p className="info-note span-all">{t("surv.detail.closeRequested")}</p>
    </DecisionForm>
  );
}
