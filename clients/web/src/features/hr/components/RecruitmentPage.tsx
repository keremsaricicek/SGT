"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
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
import type { CandidateListItem } from "../api/hrService";
import { useCandidates } from "../hooks/useHr";
import { SCREEN_RECRUITMENT } from "./screens";

export const CANDIDATE_STAGES = ["Applied", "Interview", "Offer", "Hired", "Rejected", "Withdrawn"] as const;
const OPEN_STAGES = ["Applied", "Interview", "Offer"] as const;
const DOCUMENT_TYPES = ["NationalId", "Passport", "ResidencePermit"] as const;
const CONTRACT_KINDS = ["Permanent", "FixedTerm", "PartTime", "Seasonal"] as const;

function AddCandidateForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [firstName, setFirstName] = useState("");
  const [lastName, setLastName] = useState("");
  const [contact, setContact] = useState("");
  const [position, setPosition] = useState("");
  const requestId = useRequestId(JSON.stringify([firstName, lastName, contact, position]));
  return (
    <OperationForm
      submitLabel={t("hr.recruit.add")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        firstName.trim() && lastName.trim() && position.trim()
          ? (api) =>
              createHrService(api).addCandidate({
                requestId,
                firstName: firstName.trim(),
                lastName: lastName.trim(),
                contact: contact.trim() || null,
                position: position.trim(),
                reasonCode,
              })
          : null
      }
    >
      <TextField label={t("hr.person.firstName")} value={firstName} onChange={(e) => setFirstName(e.target.value)} required autoComplete="off" />
      <TextField label={t("hr.person.lastName")} value={lastName} onChange={(e) => setLastName(e.target.value)} required autoComplete="off" />
      <TextField label={t("hr.recruit.contact")} value={contact} onChange={(e) => setContact(e.target.value)} autoComplete="off" />
      <TextField label={t("hr.contract.position")} value={position} onChange={(e) => setPosition(e.target.value)} required autoComplete="off" />
    </OperationForm>
  );
}

function HireForm({ candidate, onCancel, onDone }: { candidate: CandidateListItem; onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [birthDate, setBirthDate] = useState("");
  const [nationality, setNationality] = useState("");
  const [documentType, setDocumentType] = useState<string>(DOCUMENT_TYPES[0]);
  const [documentNumber, setDocumentNumber] = useState("");
  const [phone, setPhone] = useState("");
  const [hireDate, setHireDate] = useState("");
  const [department, setDepartment] = useState("");
  const [kind, setKind] = useState<string>(CONTRACT_KINDS[0]);
  const [startDate, setStartDate] = useState("");
  const [endDate, setEndDate] = useState("");
  const [currency, setCurrency] = useState("TRY");
  const [monthlyGross, setMonthlyGross] = useState("");
  const requestId = useRequestId(`hire:${candidate.id}`);
  return (
    <OperationForm
      submitLabel={t("hr.recruit.hire")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) => {
        const gross = Number(monthlyGross);
        const complete = birthDate && nationality.trim() && documentNumber.trim() && hireDate && department.trim() && currency.trim() && gross > 0;
        if (!complete) return null;
        return (api) =>
          createHrService(api).hireCandidate(candidate.id, {
            requestId,
            firstName: candidate.firstName,
            lastName: candidate.lastName,
            birthDate,
            nationality: nationality.trim(),
            documentType,
            documentNumber: documentNumber.trim(),
            phone: phone.trim() || null,
            hireDate,
            contract: {
              position: candidate.position,
              department: department.trim(),
              kind,
              startDate: startDate || null,
              endDate: endDate || null,
              currency: currency.trim().toUpperCase(),
              monthlyGross: String(gross),
            },
            reasonCode,
          });
      }}
    >
      <TextField label={t("hr.person.birthDate")} type="date" value={birthDate} onChange={(e) => setBirthDate(e.target.value)} required />
      <TextField label={t("hr.person.nationality")} value={nationality} onChange={(e) => setNationality(e.target.value)} required autoComplete="off" />
      <SelectField label={t("hr.person.documentType")} value={documentType} onChange={(e) => setDocumentType(e.target.value)} required>
        {DOCUMENT_TYPES.map((d) => (
          <option key={d} value={d}>{label(t, `hr.doc.${d}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("hr.person.documentNumber")} value={documentNumber} onChange={(e) => setDocumentNumber(e.target.value)} required autoComplete="off" />
      <TextField label={t("hr.recruit.phone")} value={phone} onChange={(e) => setPhone(e.target.value)} autoComplete="off" />
      <TextField label={t("hr.employee.hireDate")} type="date" value={hireDate} onChange={(e) => setHireDate(e.target.value)} required />
      <TextField label={t("hr.contract.department")} value={department} onChange={(e) => setDepartment(e.target.value)} required autoComplete="off" />
      <SelectField label={t("hr.contract.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {CONTRACT_KINDS.map((k) => (
          <option key={k} value={k}>{label(t, `hr.contract.kind.${k}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("common.from")} type="date" value={startDate} onChange={(e) => setStartDate(e.target.value)} />
      <TextField label={t("common.to")} type="date" value={endDate} onChange={(e) => setEndDate(e.target.value)} />
      <TextField label={t("common.currency")} value={currency} onChange={(e) => setCurrency(e.target.value)} required maxLength={3} />
      <TextField label={t("hr.contract.monthlyGross")} type="number" min={0} step="any" value={monthlyGross} onChange={(e) => setMonthlyGross(e.target.value)} required />
    </OperationForm>
  );
}

function CandidateActions({ row, reload }: { row: CandidateListItem; reload: () => void }) {
  const { t } = useI18n();
  const [hireOpen, setHireOpen] = useState(false);
  const move = (stage: string, text: string, variant?: "primary") => (
    <ActionButton label={text} variant={variant} call={(rc) => (api) => createHrService(api).moveCandidate(row.id, stage, rc)} onDone={reload} />
  );
  if (!(OPEN_STAGES as readonly string[]).includes(row.stage)) return null;
  return (
    <span className="row-actions">
      {row.stage === "Applied" ? move("Interview", t("hr.recruit.toInterview")) : null}
      {row.stage === "Interview" ? move("Offer", t("hr.recruit.toOffer")) : null}
      {row.stage === "Offer" ? (
        <Can screen={SCREEN_RECRUITMENT} action="hire">
          <Button size="small" variant="primary" onClick={() => setHireOpen(true)}>{t("hr.recruit.hire")}</Button>
          <OperationDialog open={hireOpen} title={t("hr.recruit.hire")} onClose={() => setHireOpen(false)}>
            <HireForm candidate={row} onCancel={() => setHireOpen(false)} onDone={() => { setHireOpen(false); reload(); }} />
          </OperationDialog>
        </Can>
      ) : null}
      {move("Rejected", t("hr.recruit.reject"))}
      {move("Withdrawn", t("hr.recruit.withdraw"))}
    </span>
  );
}

function RecruitmentContent() {
  const { t } = useI18n();
  const [stage, setStage] = useState("");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useCandidates(stage, token);
  const reload = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("screen.hr.recruitment")}
      actions={
        <Can screen={SCREEN_RECRUITMENT} action="manage">
          <Button size="small" icon="add" onClick={() => setOpen(true)}>{t("hr.recruit.add")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("hr.recruit.stage")} value={stage} onChange={(e) => setStage(e.target.value)}>
            <option value="">{t("common.all")}</option>
            {CANDIDATE_STAGES.map((s) => (
              <option key={s} value={s}>{label(t, `hr.recruit.stage.${s}`)}</option>
            ))}
          </SelectField>
        </div>
        <DataGrid<CandidateListItem>
          label={t("screen.hr.recruitment")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "name", header: t("hr.person.name"), cell: (x) => `${x.firstName} ${x.lastName}` },
            { key: "pos", header: t("hr.contract.position"), cell: (x) => x.position },
            { key: "stage", header: t("hr.recruit.stage"), cell: (x) => label(t, `hr.recruit.stage.${x.stage}`) },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => <CandidateActions row={x} reload={reload} />,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("hr.recruit.add")} onClose={() => setOpen(false)}>
        <AddCandidateForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function RecruitmentPage() {
  return (
    <ScreenGuard screen={SCREEN_RECRUITMENT}>
      <RecruitmentContent />
    </ScreenGuard>
  );
}
