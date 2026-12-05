"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { label } from "@/shared/i18n/dynamicLabel";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createHotelService } from "../api/hotelService";
import type { GuestView } from "../api/hotelService";
import { useGuests } from "../hooks/useHotel";
import { SCREEN_GUESTS } from "./screens";

export const GUEST_DOCUMENT_TYPES = ["Passport", "NationalId", "DriverLicense", "Other"] as const;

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
  const [term, setTerm] = useState("");
  const [open, setOpen] = useState(false);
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
            { key: "player", header: t("common.player"), cell: (x) => (x.playerId ? t("common.yes") : t("common.no")) },
          ]}
        />
      </Section>
      <OperationDialog open={open} title={t("hotel.guest.register")} onClose={() => setOpen(false)}>
        <RegisterGuestForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); guests.reload(); }} />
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
