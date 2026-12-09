"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";

/** Oturumdaki kasiyerin açık vardiyası (GET /api/v1/cage/shifts/mine); açık vardiya yoksa null (204). */
export function useMyShift() {
  const query = useApiQuery("cage/shifts/mine", async (api) => {
    const result = await api.client.GET("/api/v1/cage/shifts/mine");
    if (result.response.status === 204) return null;
    return api.data<{ id: string }>(Promise.resolve(result));
  });
  return { shiftId: query.data?.id ?? null, loading: query.loading, error: query.error, reload: query.reload };
}
