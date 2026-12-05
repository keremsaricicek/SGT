import type { trCross } from "./tr.cross";

/** Product switching and casino ↔ hotel cross-link strings. */
export const enCross: Record<keyof typeof trCross, string> = {
  "product.switch": "Product",
  "product.splus": "S Plus",
  "product.svista": "S Vista",
  "product.splus.brand": "S Plus · Administration",
  "product.svista.brand": "S Vista · Hotel",
  "product.home": "{product} home",
  "cross.player.open": "Open player card (S Plus)",
  "cross.player.unknown": "Player",
  "cross.reservation.open": "Open reservation (S Vista)",
  "cross.reservations.title": "Linked hotel reservations (S Vista)",
  "cross.reservations.empty": "No reservation linked to this player in the loaded records.",
  "hotel.reservation.player": "Player (S Plus)",
  "hotel.reservation.title": "Reservation {range}",
  "shift.none": "No open shift",
  "shift.mine": "{terminal} · {opened}",
};
