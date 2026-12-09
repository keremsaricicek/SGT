"use client";

import { useEffect, useState } from "react";
import { useAuth } from "./AuthProvider";

/**
 * Erişim jetonundaki `sub` talebi (kullanıcı kimliği). Yalnız arayüz kararı içindir: talep sahibine karar düğmesini
 * gizlemek için. Yetki ve dört göz kontrolü sunucuda yapılır; bu değer güvenlik sınırı değildir.
 */
export function subjectOf(token: string): string | null {
  const part = token.split(".")[1];
  if (!part) return null;
  try {
    const json = JSON.parse(atob(part.replace(/-/g, "+").replace(/_/g, "/"))) as { sub?: unknown };
    return typeof json.sub === "string" ? json.sub : null;
  } catch {
    return null;
  }
}

export function useCurrentUserId(): string | null {
  const auth = useAuth();
  const [id, setId] = useState<string | null>(null);
  useEffect(() => {
    let active = true;
    void auth.getAccessToken().then((token) => {
      if (active && token) setId(subjectOf(token));
    });
    return () => {
      active = false;
    };
  }, [auth]);
  return id;
}
