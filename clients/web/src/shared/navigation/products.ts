import type { NavEntry, NavGroup } from "./routes";
import { NAV_ENTRIES } from "./routes";

/**
 * Ürün ailesi (web paneli): tek oturum, tek giriş; ürün değiştirici yalnızca görünen menü grubunu seçer.
 * S Slot ayrı ürün değil, S Plus'ın içindeki "slot" menü grubudur.
 */
export type ProductId = "splus" | "svista";

export const PRODUCTS: readonly ProductId[] = ["splus", "svista"];

export const PRODUCT_GROUPS: Readonly<Record<ProductId, readonly NavGroup[]>> = {
  splus: ["players", "cage", "floor", "slot", "loyalty", "fb", "hr", "accounting", "reports", "assistant", "admin"],
  svista: ["hotel"],
};

export function productOfGroup(group: NavGroup): ProductId {
  return PRODUCT_GROUPS.svista.includes(group) ? "svista" : "splus";
}

function isUnder(pathname: string, href: string): boolean {
  return pathname === href || pathname.startsWith(`${href}/`);
}

/** Yol hangi ürüne ait? Menüdeki ekran yolu eşleşirse o ekranın ürünü; bilinmeyen yol (ör. ana sayfa) için null. */
export function productOfPath(pathname: string): ProductId | null {
  const match = NAV_ENTRIES.filter((e) => isUnder(pathname, e.href)).sort((a, b) => b.href.length - a.href.length)[0];
  return match ? productOfGroup(match.group) : null;
}

/** Sunucu lisans adları (GET /identity/me/licenses) → web ürünü. S Slot ayrı ürün değil, S Plus içindedir. */
const LICENSE_PRODUCT: Readonly<Record<string, ProductId>> = { SPlus: "splus", SSlot: "splus", SVista: "svista" };

/**
 * Açık ürünler: kullanıcının menüsünde ürünün en az bir ekranı görünüyorsa VE (lisans bilgisi geldiyse) müşterinin
 * lisansında o ürün varsa. Lisans bilgisi yoksa (henüz yüklenmedi/okunamadı) yalnız menüye bakılır.
 */
export function availableProducts(entries: readonly NavEntry[], licensed: readonly string[] | null = null): ProductId[] {
  const present = new Set(entries.map((e) => productOfGroup(e.group)));
  const allowed = licensed === null ? null : new Set(licensed.map((l) => LICENSE_PRODUCT[l]).filter((p): p is ProductId => p !== undefined));
  return PRODUCTS.filter((p) => present.has(p) && (allowed === null || allowed.has(p)));
}

export function entriesOfProduct(entries: readonly NavEntry[], product: ProductId): NavEntry[] {
  return entries.filter((e) => productOfGroup(e.group) === product);
}

/** Üründe hatırlanan son yol hâlâ o ürüne ait ve erişilebilirse o, yoksa ürünün ilk görünen ekranı. */
export function landingPath(product: ProductId, entries: readonly NavEntry[], remembered: string | null): string {
  const own = entriesOfProduct(entries, product);
  if (remembered && productOfPath(remembered) === product && own.some((e) => isUnder(remembered, e.href))) return remembered;
  return own[0]?.href ?? "/";
}

const LAST_PREFIX = "sgt.web.lastPath.";
const CURRENT_KEY = "sgt.web.product";

function read(key: string): string | null {
  try {
    return window.localStorage.getItem(key);
  } catch {
    return null;
  }
}

function write(key: string, value: string): void {
  try {
    window.localStorage.setItem(key, value);
  } catch {
    /* depolama kapalı olabilir; hatırlama olmadan da çalışır */
  }
}

export function rememberPath(product: ProductId, pathname: string): void {
  write(`${LAST_PREFIX}${product}`, pathname);
  write(CURRENT_KEY, product);
}

export function recalledPath(product: ProductId): string | null {
  return read(`${LAST_PREFIX}${product}`);
}

export function recalledProduct(): ProductId | null {
  const value = read(CURRENT_KEY);
  return value === "splus" || value === "svista" ? value : null;
}
