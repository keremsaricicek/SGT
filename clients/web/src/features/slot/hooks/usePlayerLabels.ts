"use client";

import { useMemo } from "react";
import type { Schemas } from "@/shared/api/client";
import { useApiQuery } from "@/shared/hooks/useApiQuery";

/**
 * Oyuncu kimliği → "oyuncu no · soyad ad" etiketi. Kimlik (UUID) ekranda gösterilmez; etiket yüklenemezse tire gösterilir.
 * Yalnız gösterim için oyuncu ayrıntısının numara ve adı okunur.
 */
export function usePlayerLabels(playerIds: readonly string[]): ReadonlyMap<string, string> {
  const key = useMemo(() => [...new Set(playerIds)].sort().join(","), [playerIds]);
  const query = useApiQuery(key ? `slot/player-labels#${key}` : null, async (api) => {
    const ids = key.split(",");
    const settled = await Promise.allSettled(
      ids.map((playerId) =>
        api.data<Schemas["PlayerView"]>(api.client.GET("/api/v1/players/{playerId}", { params: { path: { playerId } } })),
      ),
    );
    const labels = new Map<string, string>();
    settled.forEach((result, index) => {
      const playerId = ids[index];
      if (playerId !== undefined && result.status === "fulfilled") {
        const p = result.value;
        labels.set(playerId, `${p.playerNumber} · ${p.lastName} ${p.firstName}`);
      }
    });
    return labels;
  });
  return query.data ?? new Map<string, string>();
}
