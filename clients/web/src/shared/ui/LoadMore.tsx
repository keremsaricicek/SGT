"use client";

import { useT } from "@/shared/i18n/I18nProvider";
import { Button } from "./Button";

/** İmleçli listelerin altındaki "daha eski kayıtlar" düğmesi. */
export function LoadMore({ show, pending, onClick }: { show: boolean; pending: boolean; onClick: () => void }) {
  const t = useT();
  return show ? (
    <div className="form-actions">
      <Button onClick={onClick} disabled={pending}>
        {t("common.loadMore")}
      </Button>
    </div>
  ) : null;
}
