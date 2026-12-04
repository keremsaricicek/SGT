"use client";

import { useState } from "react";
import { Can, ScreenGuard } from "@/shared/access/AccessProvider";
import { useRequestId } from "@/shared/hooks/useRequestId";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { SelectField, TextField } from "@/shared/ui/form";
import { Page, Section } from "@/shared/ui/layout";
import { OperationDialog, OperationForm } from "@/shared/ui/OperationForm";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { createFbService } from "../api/fbService";
import type { Outlet } from "../api/types";
import { OUTLET_KINDS } from "../api/types";
import { useOutlets } from "../hooks/useFb";
import { SCREEN_OUTLETS } from "./screens";

function DefineOutletForm({ onCancel, onDone }: { onCancel: () => void; onDone: () => void }) {
  const { t } = useI18n();
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [kind, setKind] = useState<string>(OUTLET_KINDS[0]);
  const outletId = useRequestId(JSON.stringify([code, name, kind]));
  return (
    <OperationForm
      submitLabel={t("common.save")}
      onCancel={onCancel}
      onDone={onDone}
      build={(reasonCode) =>
        code.trim() && name.trim()
          ? (api) => createFbService(api).defineOutlet({ outletId, code: code.trim(), name: name.trim(), kind, reasonCode })
          : null
      }
    >
      <TextField label={t("common.code")} value={code} onChange={(e) => setCode(e.target.value)} required maxLength={20} />
      <TextField label={t("common.name")} value={name} onChange={(e) => setName(e.target.value)} required />
      <SelectField label={t("common.kind")} value={kind} onChange={(e) => setKind(e.target.value)} required>
        {OUTLET_KINDS.map((k) => (
          <option key={k} value={k}>
            {t(`fb.outletKind.${k}`)}
          </option>
        ))}
      </SelectField>
    </OperationForm>
  );
}

function OutletsContent() {
  const { t } = useI18n();
  const outlets = useOutlets();
  const [open, setOpen] = useState(false);
  return (
    <Page
      title={t("fb.outlets.title")}
      meta={outlets.data ? t("common.records", { count: outlets.data.length }) : null}
      actions={
        <>
          <Can screen={SCREEN_OUTLETS} action="define">
            <Button icon="add" onClick={() => setOpen(true)}>{t("fb.outlets.new")}</Button>
          </Can>
          <Button icon="refresh" onClick={outlets.reload}>{t("common.refresh")}</Button>
        </>
      }
    >
      <ProblemAlert error={outlets.error} />
      <Section flush>
        <DataGrid<Outlet>
          label={t("fb.outlets.title")}
          rows={outlets.data}
          loading={outlets.loading}
          rowKey={(o) => o.id}
          columns={[
            { key: "code", header: t("common.code"), cell: (o) => <code>{o.code}</code> },
            { key: "name", header: t("common.name"), cell: (o) => o.name },
            { key: "kind", header: t("common.kind"), cell: (o) => t(`fb.outletKind.${o.kind as "CasinoBar"}`) },
          ]}
        />
      </Section>
      <OperationDialog open={open} title={t("fb.outlets.new")} onClose={() => setOpen(false)}>
        <DefineOutletForm
          onCancel={() => setOpen(false)}
          onDone={() => {
            setOpen(false);
            outlets.reload();
          }}
        />
      </OperationDialog>
    </Page>
  );
}

export function OutletsPage() {
  return (
    <ScreenGuard screen={SCREEN_OUTLETS}>
      <OutletsContent />
    </ScreenGuard>
  );
}
