"use client";

import { useCursorList } from "@/shared/hooks/useCursorList";
import type { CashCompPayout } from "../api/cashCompsService";
import { createCashCompsService } from "../api/cashCompsService";

export function useCashComps(status: string, refreshToken: number) {
  return useCursorList<CashCompPayout>(`cash-comps?${status}#${refreshToken}`, (api, cursor) =>
    createCashCompsService(api).list({ status: status || undefined, cursor }),
  );
}
