"use client";

import { useCallback, useState } from "react";
import type { SgtApi } from "@/shared/api/client";
import { useApi } from "@/shared/api/ApiProvider";
import { useApiQuery } from "./useApiQuery";

export interface CursorPage<T> {
  readonly items: readonly T[];
  readonly nextCursor: string | null;
}

interface More<T> {
  readonly base: CursorPage<T>;
  readonly items: readonly T[];
  readonly cursor: string | null;
  readonly error: unknown;
}

/**
 * İmleçli (cursor) liste: ilk sayfa anahtar değişince yüklenir, "daha eski kayıtlar" sonraki sayfayı ekler.
 * Yeniden yükleme (reload) ek sayfaları atar ve ilk sayfadan başlar.
 */
export function useCursorList<T>(key: string | null, fetchPage: (api: SgtApi, cursor: string | null) => Promise<CursorPage<T>>) {
  const runner = useApi();
  const first = useApiQuery(key, (api) => fetchPage(api, null));
  const [more, setMore] = useState<More<T> | null>(null);
  const [loadingMore, setLoadingMore] = useState(false);

  const base = first.data;
  const extra = more !== null && more.base === base ? more : null;
  const cursor = extra ? extra.cursor : (base?.nextCursor ?? null);
  const items = base ? [...base.items, ...(extra?.items ?? [])] : undefined;

  const loadMore = useCallback(async () => {
    if (!base || cursor === null) return;
    setLoadingMore(true);
    try {
      const page = await runner.run((api) => fetchPage(api, cursor));
      setMore((prev) => ({
        base,
        items: [...(prev && prev.base === base ? prev.items : []), ...page.items],
        cursor: page.nextCursor,
        error: undefined,
      }));
    } catch (error: unknown) {
      setMore((prev) => ({ base, items: prev && prev.base === base ? prev.items : [], cursor, error }));
    } finally {
      setLoadingMore(false);
    }
  }, [base, cursor, runner, fetchPage]);

  return {
    items,
    loading: first.loading,
    error: first.error ?? extra?.error,
    hasMore: cursor !== null,
    loadingMore,
    loadMore,
    reload: first.reload,
  };
}
