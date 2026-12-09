"use client";

import { useCursorList } from "@/shared/hooks/useCursorList";
import type { PromoCashMovement } from "../api/promoCashService";
import { createPromoCashService } from "../api/promoCashService";

export function usePromoCash(status: string, kind: string, refreshToken: number) {
  return useCursorList<PromoCashMovement>(`promo-cash?${status}|${kind}#${refreshToken}`, (api, cursor) =>
    createPromoCashService(api).list({ status: status || undefined, kind: kind || undefined, cursor }),
  );
}
