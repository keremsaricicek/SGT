"use client";

import { useState } from "react";
import { Can, ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextAreaField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { GUEST_NOTES_MAX, GUEST_PREFERENCES_MAX, GUEST_VIP_LEVELS, createHotelService } from "../api/hotelService";
import type { GuestProfileView, GuestView } from "../api/hotelService";
import { useGuests } from "../hooks/useHotel";
import { SCREEN_GUESTS } from "./screens";

export const GUEST_DOCUMENT_TYPES = ["Passport", "NationalId", "DriverLicense", "Other"] as const;

/** Profil düzenleme: VIP, tercihler, notlar. Serbest metin alanlarına kişisel/sağlık verisi yazılmaz (uyarı formda). */
function ProfileEditor({ guest, profile, canUpdate, onCancel, onDone }: { guest: GuestView; profile: GuestProfileView; canUpdate: boolean; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [vipLevel, setVipLevel] = useState<string>(profile.vipLevel);
  const [preferences, setPreferences] = useState(profile.preferences ?? "");
  const [notes, setNotes] = useState(profile.notes ?? "");
  if (!canUpdate) {
    return (
      <dl className="props">
        <dt>{t("hotel.guest.vipLevel")}</dt>
        <dd>{label(t, `hotel.guest.vip.${profile.vipLevel}`)}</dd>
        <dt>{t("hotel.guest.preferences")}</dt>
        <dd>{profile.preferences ?? "—"}</dd>
        <dt>{t("hotel.guest.notes")}</dt>
        <dd>{profile.notes ?? "—"}</dd>
      </dl>
    );
  }
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        preferences.length <= GUEST_PREFERENCES_MAX && notes.length <= GUEST_NOTES_MAX
          ? (api) =>
              createHotelService(api).updateGuestProfile(guest.id, {
                vipLevel,
                preferences: preferences.trim() || null,
                notes: notes.trim() || null,
                reasonCode,
              })
          : null
      }
    >
      <SelectField label={t("hotel.guest.vipLevel")} value={vipLevel} onChange={(e) => setVipLevel(e.target.value)} required>
        {GUEST_VIP_LEVELS.map((v) => (
          <option key={v} value={v}>{label(t, `hotel.guest.vip.${v}`)}</option>
        ))}
      </SelectField>
      <p className="info-note span-all">{t("hotel.guest.privacyWarning")}</p>
      <TextAreaField label={`${t("hotel.guest.preferences")} (${preferences.length}/${GUEST_PREFERENCES_MAX})`} value={preferences} maxLength={GUEST_PREFERENCES_MAX} onChange={(e) => setPreferences(e.target.value)} className="span-all" />
      <TextAreaField label={`${t("hotel.guest.notes")} (${notes.length}/${GUEST_NOTES_MAX})`} value={notes} maxLength={GUEST_NOTES_MAX} onChange={(e) => setNotes(e.target.value)} className="span-all" />
    </OperationForm>
  );
}

function ProfileDialogBody({ guest, canUpdate, onCancel, onDone }: { guest: GuestView; canUpdate: boolean; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const profile = useApiQuery(`hotel/guests/${guest.id}/profile`, (api) => createHotelService(api).guestProfile(guest.id));
  if (profile.error) return <ProblemAlert error={profile.error} />;
  if (!profile.data) return <p role="status">{t("app.loading")}</p>;
  return <ProfileEditor guest={guest} profile={profile.data} canUpdate={canUpdate} onCancel={onCancel} onDone={onDone} />;
}

function RegisterGuestForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [firstName, setFirstName] = useState("");
  const [lastName, setLastName] = useState("");
  const [nationality, setNationality] = useState("");
  const [documentType, setDocumentType] = useState<string>(GUEST_DOCUMENT_TYPES[0]);
  const [documentNumber, setDocumentNumber] = useState("");
  const [birthDate, setBirthDate] = useState("");
  const [phone, setPhone] = useState("");
  const guestId = useRequestId(JSON.stringify([firstName, lastName, nationality, documentType, documentNumber, birthDate, phone]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        firstName.trim() && lastName.trim() && nationality.trim() && documentNumber.trim()
          ? (api) =>
              createHotelService(api).registerGuest({
                guestId,
                firstName: firstName.trim(),
                lastName: lastName.trim(),
                nationality: nationality.trim(),
                birthDate: birthDate || null,
                documentType,
                documentNumber: documentNumber.trim(),
                phone: phone.trim() || null,
                reasonCode,
              })
          : null
      }
    >
      <TextField label={t("hotel.guest.firstName")} value={firstName} onChange={(e) => setFirstName(e.target.value)} required />
      <TextField label={t("hotel.guest.lastName")} value={lastName} onChange={(e) => setLastName(e.target.value)} required />
      <TextField label={t("hotel.guest.nationality")} value={nationality} onChange={(e) => setNationality(e.target.value)} required />
      <SelectField label={t("hotel.guest.documentType")} value={documentType} onChange={(e) => setDocumentType(e.target.value)} required>
        {GUEST_DOCUMENT_TYPES.map((d) => (
          <option key={d} value={d}>{label(t, `hotel.guest.doc.${d}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("hotel.guest.documentNumber")} value={documentNumber} onChange={(e) => setDocumentNumber(e.target.value)} required autoComplete="off" />
      <TextField label={t("hotel.guest.birthDate")} type="date" value={birthDate} onChange={(e) => setBirthDate(e.target.value)} />
      <TextField label={t("common.phone")} value={phone} onChange={(e) => setPhone(e.target.value)} />
    </OperationForm>
  );
}

function GuestsContent() {
  const { t } = useI18n();
  const { policy } = useAccess();
  const [term, setTerm] = useState("");
  const [open, setOpen] = useState(false);
  const [profileOf, setProfileOf] = useState<GuestView | null>(null);
  const guests = useGuests(term);
  return (
    <Page
      title={t("screen.hotel.guests")}
      actions={
        <Can screen={SCREEN_GUESTS} action="create">
          <Button size="small" icon="personAdd" onClick={() => setOpen(true)}>{t("hotel.guest.register")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={guests.error} />
      <Section flush>
        <div className="grid-filter">
          <TextField label={t("hotel.guest.search")} value={term} onChange={(e) => setTerm(e.target.value)} autoComplete="off" placeholder={t("hotel.guest.searchHint")} />
        </div>
        {guests.data?.hasMore ? <p role="status">{t("hotel.guest.hasMore")}</p> : null}
        <DataGrid<GuestView>
          label={t("screen.hotel.guests")}
          rows={term.trim().length >= 2 ? guests.data?.items : []}
          loading={guests.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "name", header: t("hotel.guest.name"), cell: (x) => `${x.firstName} ${x.lastName}` },
            { key: "nat", header: t("hotel.guest.nationality"), cell: (x) => x.nationality },
            { key: "doc", header: t("hotel.guest.documentType"), cell: (x) => `${label(t, `hotel.guest.doc.${x.documentType}`)} · ****${x.documentLast4}` },
            { key: "vip", header: t("hotel.guest.vipLevel"), cell: (x) => label(t, `hotel.guest.vip.${x.vipLevel}`) },
            { key: "player", header: t("common.player"), cell: (x) => (x.playerId ? t("common.yes") : t("common.no")) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) =>
                policy.can(SCREEN_GUESTS, "view_profile") ? (
                  <Button size="small" onClick={() => setProfileOf(x)}>{t("hotel.guest.profile")}</Button>
                ) : null,
            },
          ]}
        />
      </Section>
      <OperationDialog open={open} title={t("hotel.guest.register")} onClose={() => setOpen(false)}>
        <RegisterGuestForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); guests.reload(); }} />
      </OperationDialog>
      <OperationDialog open={profileOf !== null} title={profileOf ? `${t("hotel.guest.profile")}: ${profileOf.firstName} ${profileOf.lastName}` : ""} onClose={() => setProfileOf(null)}>
        {profileOf ? (
          <ProfileDialogBody
            guest={profileOf}
            canUpdate={policy.can(SCREEN_GUESTS, "update_profile")}
            onCancel={() => setProfileOf(null)}
            onDone={() => {
              setProfileOf(null);
              guests.reload();
            }}
          />
        ) : null}
      </OperationDialog>
    </Page>
  );
}

export function GuestsPage() {
  return (
    <ScreenGuard screen={SCREEN_GUESTS}>
      <GuestsContent />
    </ScreenGuard>
  );
}
