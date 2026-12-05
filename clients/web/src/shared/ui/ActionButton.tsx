"use client";

import { useState } from "react";
import type { ReactNode } from "react";
import type { IconName } from "./Icon";
import type { ApiCall } from "./OperationForm";
import { Button } from "./Button";
import type { ButtonVariant } from "./Button";
import { OperationDialog, OperationForm } from "./OperationForm";

interface ActionButtonProps {
  readonly label: string;
  /** Pencere başlığı; boşsa etiket kullanılır. */
  readonly title?: string;
  readonly icon?: IconName;
  readonly variant?: ButtonVariant;
  readonly disabled?: boolean;
  /** Gerekçe kodu alınınca API çağrısını kurar. */
  readonly call: (reasonCode: string) => ApiCall;
  /** Tek alanlı işlemler için açıklama; formun üstünde gösterilir. */
  readonly children?: ReactNode;
  readonly onDone?: () => void;
}

/** Tek işlemlik düğme: her işlem kendi penceresinde açılır, gerekçe kodu ister (Spec 013 KK5, Spec 001 KK12). */
export function ActionButton({ label, title, icon, variant, disabled, call, children, onDone }: ActionButtonProps) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button size="small" icon={icon} variant={variant} disabled={disabled} onClick={() => setOpen(true)}>
        {label}
      </Button>
      <OperationDialog open={open} title={title ?? label} onClose={() => setOpen(false)}>
        <OperationForm
          submitLabel={label}
          onCancel={() => setOpen(false)}
          onDone={() => {
            setOpen(false);
            onDone?.();
          }}
          build={(reasonCode) => call(reasonCode)}
        >
          {children}
        </OperationForm>
      </OperationDialog>
    </>
  );
}
