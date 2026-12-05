"use client";

import { useI18n } from "@/shared/i18n/I18nProvider";
import { SelectField } from "@/shared/ui/form";
import type { SlotMachine } from "../api/slotService";

interface Props {
  readonly machines: readonly SlotMachine[] | undefined;
  /** Makine kimliği (seçenek değeri); ekranda yalnızca varlık numarası ve konum gösterilir. */
  readonly value: string;
  readonly onChange: (machineId: string) => void;
  readonly label?: string;
  /** Süzgeçlerde "Tümü" seçeneği; formlarda ilk seçenek "Makine seçin" olur. */
  readonly allowAll?: boolean;
  readonly required?: boolean;
}

export function MachineSelectField({ machines, value, onChange, label, allowAll = false, required = false }: Props) {
  const { t } = useI18n();
  return (
    <SelectField label={label ?? t("slot.field.machine")} value={value} onChange={(e) => onChange(e.target.value)} required={required}>
      <option value="">{allowAll ? t("common.all") : t("slot.machine.pick")}</option>
      {(machines ?? []).map((m) => (
        <option key={m.machineId} value={m.machineId}>
          {m.assetNumber} · {m.location}
        </option>
      ))}
    </SelectField>
  );
}
