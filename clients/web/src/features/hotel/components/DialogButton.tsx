"use client";

import { useState } from "react";
import type { ReactNode } from "react";
import { Button } from "@/shared/ui/Button";
import type { ButtonVariant } from "@/shared/ui/Button";
import type { IconName } from "@/shared/ui/Icon";
import { OperationDialog } from "@/shared/ui/OperationForm";

export interface DialogContext {
  /** Pencereyi kapatır (form her açılışta sıfırdan kurulur). */
  readonly close: () => void;
  /** Pencere açık kalır; üst bileşen veriyi yeniden okusun. */
  readonly changed: () => void;
}

interface DialogButtonProps {
  readonly label: string;
  readonly title?: string;
  readonly icon?: IconName;
  readonly variant?: ButtonVariant;
  readonly disabled?: boolean;
  readonly onChanged?: () => void;
  readonly children: (context: DialogContext) => ReactNode;
}

/** Her işlem kendi penceresinde açılır (Spec 013 KK5): düğme + pencere; içerik yalnız açıkken kurulur, alanlar kapanınca sıfırlanır. */
export function DialogButton({ label, title, icon, variant, disabled, onChanged, children }: DialogButtonProps) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button size="small" icon={icon} variant={variant} disabled={disabled} onClick={() => setOpen(true)}>
        {label}
      </Button>
      <OperationDialog open={open} title={title ?? label} onClose={() => setOpen(false)}>
        {open ? children({ close: () => setOpen(false), changed: () => onChanged?.() }) : null}
      </OperationDialog>
    </>
  );
}
