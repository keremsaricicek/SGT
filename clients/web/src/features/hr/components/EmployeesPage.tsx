"use client";

import Link from "next/link";
import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { CURRENCIES } from "@/shared/format/decimal";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { label } from "@/shared/i18n/dynamicLabel";
import { routes } from "@/shared/navigation/routes";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { LoadMore } from "@/shared/ui/LoadMore";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { StatusBadge } from "@/shared/ui/status";
import { createHrService } from "../api/hrService";
import type { EmployeeListItem } from "../api/hrService";
import { useEmployeeList } from "../hooks/useHr";
import { SCREEN_EMPLOYEES } from "./screens";

export const CONTRACT_KINDS = ["Permanent", "FixedTerm", "PartTime", "Seasonal"] as const;
export const IDENTITY_DOCUMENT_TYPES = ["NationalId", "Passport", "ResidencePermit"] as const;

function HireForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [f, setF] = useState({ firstName: "", lastName: "", birthDate: "", nationality: "", documentType: IDENTITY_DOCUMENT_TYPES[0] as string, documentNumber: "", phone: "", hireDate: "" });
  const [c, setC] = useState({ position: "", department: "", kind: CONTRACT_KINDS[0] as string, startDate: "", endDate: "", currency: "TRY", monthlyGross: "" });
  const requestId = useRequestId(JSON.stringify([f, c]));
  const set = (k: keyof typeof f) => (e: { target: { value: string } }) => setF({ ...f, [k]: e.target.value });
  const setContract = (k: keyof typeof c) => (e: { target: { value: string } }) => setC({ ...c, [k]: e.target.value });
  const ready = f.firstName && f.lastName && f.birthDate && f.nationality && f.documentNumber && f.hireDate && c.position && c.department && c.startDate && c.monthlyGross;
  return (
    <OperationForm
      submitLabel={t("hr.employee.hire")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        ready
          ? (api) =>
              createHrService(api).hire({
                requestId,
                firstName: f.firstName.trim(),
                lastName: f.lastName.trim(),
                birthDate: f.birthDate,
                nationality: f.nationality.trim(),
                documentType: f.documentType,
                documentNumber: f.documentNumber.trim(),
                phone: f.phone.trim() || null,
                hireDate: f.hireDate,
                contract: {
                  position: c.position.trim(),
                  department: c.department.trim(),
                  kind: c.kind,
                  startDate: c.startDate,
                  endDate: c.endDate || null,
                  currency: c.currency,
                  monthlyGross: c.monthlyGross.trim(),
                },
                reasonCode,
              })
          : null
      }
    >
      <TextField label={t("hr.person.firstName")} value={f.firstName} onChange={set("firstName")} required />
      <TextField label={t("hr.person.lastName")} value={f.lastName} onChange={set("lastName")} required />
      <TextField label={t("hr.person.birthDate")} type="date" value={f.birthDate} onChange={set("birthDate")} required />
      <TextField label={t("hr.person.nationality")} value={f.nationality} onChange={set("nationality")} required />
      <SelectField label={t("hr.person.documentType")} value={f.documentType} onChange={set("documentType")} required>
        {IDENTITY_DOCUMENT_TYPES.map((d) => (
          <option key={d} value={d}>{label(t, `hr.doc.${d}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("hr.person.documentNumber")} value={f.documentNumber} onChange={set("documentNumber")} required autoComplete="off" />
      <TextField label={t("hr.employee.hireDate")} type="date" value={f.hireDate} onChange={set("hireDate")} required />
      <TextField label={t("common.phone")} value={f.phone} onChange={set("phone")} />
      <h3 className="span-all">{t("hr.contract.title")}</h3>
      <TextField label={t("hr.contract.position")} value={c.position} onChange={setContract("position")} required />
      <TextField label={t("hr.contract.department")} value={c.department} onChange={setContract("department")} required />
      <SelectField label={t("hr.contract.kind")} value={c.kind} onChange={setContract("kind")} required>
        {CONTRACT_KINDS.map((k) => (
          <option key={k} value={k}>{label(t, `hr.contract.kind.${k}`)}</option>
        ))}
      </SelectField>
      <TextField label={t("common.from")} type="date" value={c.startDate} onChange={setContract("startDate")} required />
      <TextField label={t("common.to")} type="date" value={c.endDate} onChange={setContract("endDate")} />
      <SelectField label={t("common.currency")} value={c.currency} onChange={setContract("currency")} required>
        {CURRENCIES.map((x) => (
          <option key={x}>{x}</option>
        ))}
      </SelectField>
      <TextField label={t("hr.contract.monthlyGross")} inputMode="decimal" value={c.monthlyGross} onChange={setContract("monthlyGross")} required />
    </OperationForm>
  );
}

function EmployeesContent() {
  const { t } = useI18n();
  const [status, setStatus] = useState("Active");
  const [term, setTerm] = useState("");
  const [token, setToken] = useState(0);
  const [open, setOpen] = useState(false);
  const list = useEmployeeList(status, term.trim(), token);
  const reload = () => setToken((n) => n + 1);
  return (
    <Page
      title={t("screen.hr.employees")}
      actions={
        <Can screen={SCREEN_EMPLOYEES} action="create">
          <Button size="small" icon="personAdd" onClick={() => setOpen(true)}>{t("hr.employee.hire")}</Button>
        </Can>
      }
    >
      <ProblemAlert error={list.error} />
      <Section flush>
        <div className="grid-filter">
          <SelectField label={t("common.status")} value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("common.all")}</option>
            <option value="Active">{t("status.Active")}</option>
            <option value="Terminated">{t("status.Terminated")}</option>
          </SelectField>
          <TextField label={t("common.search")} value={term} onChange={(e) => setTerm(e.target.value)} autoComplete="off" />
        </div>
        <DataGrid<EmployeeListItem>
          label={t("screen.hr.employees")}
          rows={list.items}
          loading={list.loading}
          rowKey={(x) => x.id}
          columns={[
            { key: "no", header: t("hr.employee.number"), cell: (x) => x.number },
            { key: "name", header: t("hr.person.name"), cell: (x) => `${x.firstName} ${x.lastName}` },
            { key: "status", header: t("common.status"), cell: (x) => <StatusBadge status={x.status} /> },
            {
              key: "actions",
              header: <span className="visually-hidden">{t("common.operations")}</span>,
              className: "actions",
              cell: (x) => <Link className="btn small" href={routes.hrEmployee(x.id)}>{t("common.details")}</Link>,
            },
          ]}
        />
        <LoadMore show={list.hasMore} pending={list.loadingMore} onClick={() => void list.loadMore()} />
      </Section>
      <OperationDialog open={open} title={t("hr.employee.hire")} onClose={() => setOpen(false)}>
        <HireForm onCancel={() => setOpen(false)} onDone={() => { setOpen(false); reload(); }} />
      </OperationDialog>
    </Page>
  );
}

export function EmployeesPage() {
  return (
    <ScreenGuard screen={SCREEN_EMPLOYEES}>
      <EmployeesContent />
    </ScreenGuard>
  );
}
