import { hasKey } from "./I18nProvider";
import type { Translate } from "./I18nProvider";

/** Dinamik kodlu etiket (ör. `hotel.folio.kind.${kind}`): sözlükte yoksa kodun kendisi yazılır. */
export function label(t: Translate, key: string): string {
  return hasKey(key) ? t(key) : key;
}
