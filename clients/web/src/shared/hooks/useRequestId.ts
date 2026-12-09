"use client";

import { useMemo } from "react";
import { newRequestId } from "@/shared/format/decimal";

/**
 * Komut için istemci kaynaklı idempotency anahtarı. Aynı içerik (parmak izi) tekrar gönderilirse aynı anahtar
 * kullanılır (ağ hatasında güvenli yeniden deneme); içerik değişince yeni anahtar üretilir.
 */
export function useRequestId(fingerprint: string): string {
  return useMemo(() => newRequestId(), [fingerprint]); // eslint-disable-line react-hooks/exhaustive-deps -- parmak izi değişince yeni anahtar
}
