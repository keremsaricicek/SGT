"use client";

import { useCursorList } from "@/shared/hooks/useCursorList";
import type { FbCashReceipt } from "../api/fbCashService";
import { createFbCashService } from "../api/fbCashService";

export function useFbCash(status: string, refreshToken: number) {
  return useCursorList<FbCashReceipt>(`fb-cash?${status}#${refreshToken}`, (api, cursor) =>
    createFbCashService(api).list({ status: status || undefined, cursor }),
  );
}
