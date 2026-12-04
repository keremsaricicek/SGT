import type { IconName } from "@/shared/ui/Icon";

/**
 * Web panelindeki sayfalar ve bağlı oldukları ekran kodları. Menü, yalnızca kullanıcının menüsünde
 * (GET /identity/me/menu) bulunan ve burada web sayfası olan ekranları gösterir.
 */
export type NavGroup = "players" | "cage" | "floor" | "loyalty" | "reports" | "admin";

/** Yan menüdeki grup sırası (Spec 013 KK4); kısayol sırası NAV_ENTRIES sırasıdır ve bununla uyumludur. */
export const NAV_GROUPS: readonly NavGroup[] = ["players", "cage", "floor", "loyalty", "reports", "admin"];

export interface NavEntry {
  readonly screen: string;
  readonly href: string;
  readonly group: NavGroup;
  readonly icon: IconName;
}

export const NAV_ENTRIES: readonly NavEntry[] = [
  { screen: "player.search", href: "/oyuncular", group: "players", icon: "person" },
  { screen: "player.entry", href: "/giris-kontrol", group: "players", icon: "entry" },
  { screen: "player.restrictions", href: "/kisitlamalar", group: "players", icon: "restricted" },
  { screen: "player.host", href: "/host", group: "players", icon: "people" },
  { screen: "player.birthdays", href: "/dogum-gunleri", group: "players", icon: "gift" },
  { screen: "vault.stock", href: "/kasa/ana-kasa", group: "cage", icon: "vault" },
  { screen: "vault.transfer", href: "/kasa/devir", group: "cage", icon: "handshake" },
  { screen: "cage.comp_payout", href: "/kasa/comp-odeme", group: "cage", icon: "money" },
  { screen: "account.player", href: "/hesap", group: "cage", icon: "wallet" },
  { screen: "account.reconciliation", href: "/mutabakat", group: "cage", icon: "chart" },
  { screen: "account.handrejects", href: "/reddedilen-eller", group: "cage", icon: "warning" },
  { screen: "marker.follow", href: "/marker", group: "cage", icon: "receipt" },
  { screen: "crypto.purchase", href: "/kripto", group: "cage", icon: "coins" },
  { screen: "live.hands", href: "/inspector", group: "floor", icon: "tablet" },
  { screen: "live.chip_tracking", href: "/canli-chip", group: "floor", icon: "table" },
  { screen: "live.devices", href: "/cihazlar", group: "floor", icon: "tablet" },
  { screen: "loyalty.comp", href: "/loyalty/comp", group: "loyalty", icon: "gift" },
  { screen: "loyalty.rules", href: "/loyalty/kurallar", group: "loyalty", icon: "document" },
  { screen: "loyalty.points", href: "/loyalty/puan-duzeltme", group: "loyalty", icon: "coins" },
  { screen: "report.daily", href: "/raporlar/gunluk", group: "reports", icon: "report" },
  { screen: "report.live_floor", href: "/reports/live-floor", group: "reports", icon: "table" },
  { screen: "report.targets", href: "/reports/management-panel", group: "reports", icon: "chart" },
  { screen: "admin.roles", href: "/yetki/roller", group: "admin", icon: "roles" },
  { screen: "admin.users", href: "/yetki/kullanicilar", group: "admin", icon: "people" },
  { screen: "admin.permission_history", href: "/yetki/gecmis", group: "admin", icon: "history" },
  { screen: "admin.settings", href: "/kur", group: "admin", icon: "rates" },
  { screen: "admin.audit", href: "/denetim", group: "admin", icon: "audit" },
  { screen: "settings.finance", href: "/ayarlar/tesis", group: "admin", icon: "settings" },
  { screen: "admin.integrations", href: "/entegrasyon", group: "admin", icon: "integration" },
];

export const routes = {
  home: "/",
  roles: "/yetki/roller",
  role: (roleId: string) => `/yetki/roller/${encodeURIComponent(roleId)}`,
  users: "/yetki/kullanicilar",
  userAccess: (userId: string) => `/yetki/kullanicilar/${encodeURIComponent(userId)}`,
  permissionHistory: "/yetki/gecmis",
  players: "/oyuncular",
  player: (playerId: string) => `/oyuncular/${encodeURIComponent(playerId)}`,
  exchangeRates: "/kur",
  vault: "/kasa/ana-kasa",
  drawerTransfer: "/kasa/devir",
  cashComps: "/kasa/comp-odeme",
  inspector: "/inspector",
  liveChips: "/canli-chip",
  entryCheck: "/giris-kontrol",
  activeRestrictions: "/kisitlamalar",
  comps: "/loyalty/comp",
  loyaltyRules: "/loyalty/kurallar",
  accounts: "/hesap",
  account: (playerId: string) => `/hesap/${encodeURIComponent(playerId)}`,
  accountReconciliation: "/mutabakat",
  rejectedHands: "/reddedilen-eller",
  markers: "/marker",
  crypto: "/kripto",
  facilitySettings: "/ayarlar/tesis",
  dailyReport: "/raporlar/gunluk",
  liveFloor: "/reports/live-floor",
  managementPanel: "/reports/management-panel",
  hosts: "/host",
  birthdays: "/dogum-gunleri",
  devices: "/cihazlar",
  pointsAdjustment: "/loyalty/puan-duzeltme",
  audit: "/denetim",
  integration: "/entegrasyon",
} as const;

export function visibleNav(canView: (screen: string) => boolean): NavEntry[] {
  return NAV_ENTRIES.filter((entry) => canView(entry.screen));
}
