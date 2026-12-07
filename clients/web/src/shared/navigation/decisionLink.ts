"use client";

import { useMemo, useSyncExternalStore } from "react";

/** Onay kutusundan gelen "karara git" bağlantısı: ?karar=<talep kimliği>. Metin (özet) bağlantıdan alınmaz. */
export interface DecisionLink {
  readonly id: string;
}

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const CHANGED = "sgt:decision-link";

export function parseDecisionLink(search: string): DecisionLink | null {
  const params = new URLSearchParams(search);
  const id = params.get("karar");
  if (!id || !GUID.test(id)) return null;
  return { id };
}

/** Bağlantı yalnızca bir kez açılır: kapanınca adres çubuğundan parametreler silinir. */
export function clearDecisionLink(): void {
  try {
    const url = new URL(window.location.href);
    url.searchParams.delete("karar");
    url.searchParams.delete("ozet"); // eski bağlantılardaki artık kullanılmayan parametre
    window.history.replaceState(window.history.state, "", url.toString());
    window.dispatchEvent(new Event(CHANGED));
  } catch {
    /* adres çubuğu yazılamıyorsa bağlantı açık kalır; işlev etkilenmez */
  }
}

function subscribe(onChange: () => void): () => void {
  window.addEventListener("popstate", onChange);
  window.addEventListener(CHANGED, onChange);
  return () => {
    window.removeEventListener("popstate", onChange);
    window.removeEventListener(CHANGED, onChange);
  };
}

/** Tarayıcıdaki karar bağlantısı; sunucuda ve ilk işlemede null (istemcide adres okunduğunda güncellenir). */
export function useDecisionLink(): DecisionLink | null {
  const search = useSyncExternalStore(
    subscribe,
    () => window.location.search,
    () => "",
  );
  return useMemo(() => parseDecisionLink(search), [search]);
}
