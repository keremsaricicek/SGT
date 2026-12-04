"use client";

import { useCallback, useEffect, useState } from "react";

/** Belirli aralıkla (ms) yenileme sayacı; `enabled` false ise durur. Canlı görünümler sayacı sorgu anahtarına ekler. */
export function useRefreshTicker(enabled: boolean, everyMs: number): [number, () => void] {
  const [tick, setTick] = useState(0);
  useEffect(() => {
    if (!enabled) return;
    const id = window.setInterval(() => setTick((n) => n + 1), everyMs);
    return () => window.clearInterval(id);
  }, [enabled, everyMs]);
  const bump = useCallback(() => setTick((n) => n + 1), []);
  return [tick, bump];
}
