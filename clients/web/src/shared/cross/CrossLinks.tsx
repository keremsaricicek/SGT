"use client";

import Link from "next/link";
import { useAccess } from "@/shared/access/AccessProvider";
import type { Schemas } from "@/shared/api/client";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useT } from "@/shared/i18n/I18nProvider";
import { routes } from "@/shared/navigation/routes";
import { Section } from "@/shared/ui/layout";
import { StatusBadge } from "@/shared/ui/status";

/**
 * Casino ↔ otel çapraz bağlantıları. Bağlantı yalnızca hedef ekranı görme yetkisi varsa tıklanabilir;
 * hedef yol başka ürüne aitse ürün değiştirici otomatik geçer (kimlik yolda taşınır, oturum aynı kalır).
 */
export const SCREEN_PLAYER_PROFILE = "player.profile";
export const SCREEN_HOTEL_RESERVATIONS = "hotel.reservations";

/** Oyuncu adı (kimlik yerine) ve yetkiliyse S Plus oyuncu kartına bağlantı. */
export function PlayerLink({ playerId }: { playerId: string }) {
  const t = useT();
  const { policy } = useAccess();
  const canOpen = policy.canView(SCREEN_PLAYER_PROFILE);
  const player = useApiQuery(canOpen ? `players/${playerId}` : null, (api) =>
    api.data<Schemas["PlayerView"]>(api.client.GET("/api/v1/players/{playerId}", { params: { path: { playerId } } })),
  );
  const name = player.data ? `${player.data.lastName}, ${player.data.firstName}` : t("cross.player.unknown");
  if (!canOpen) return <span>{name}</span>;
  return (
    <Link className="cross-link" href={routes.player(playerId)} title={t("cross.player.open")}>
      {name}
      {player.data ? <span className="muted">{player.data.playerNumber}</span> : null}
    </Link>
  );
}

/** Oyuncunun bağlı otel rezervasyonları. Sunucuda oyuncuya göre filtre yok: yüklenen sayfalardan süzülür. */
export function LinkedReservations({ playerId }: { playerId: string }) {
  const t = useT();
  const { policy } = useAccess();
  const canOpen = policy.canView(SCREEN_HOTEL_RESERVATIONS);
  const rows = useApiQuery(canOpen ? `cross/reservations/${playerId}` : null, async (api) => {
    const page = await api.data<Schemas["ReservationPage"]>(api.client.GET("/api/v1/hotel/reservations", { params: { query: { take: 100 } } }));
    return page.items.filter((r) => r.playerId === playerId);
  });
  if (!canOpen) return null;
  return (
    <Section title={t("cross.reservations.title")}>
        {rows.data && rows.data.length === 0 ? <p className="muted">{t("cross.reservations.empty")}</p> : null}
        <ul className="plain-list">
          {(rows.data ?? []).map((r) => (
            <li key={r.id}>
              <Link className="cross-link" href={routes.hotelReservation(r.id)} title={t("cross.reservation.open")}>
                {r.arrival} → {r.departure}
              </Link>{" "}
              <StatusBadge status={r.status} />
            </li>
          ))}
        </ul>
    </Section>
  );
}
