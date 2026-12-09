"use client";

import { ScreenGuard } from "@/shared/access/AccessProvider";
import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { label } from "@/shared/i18n/dynamicLabel";
import { Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";

const SCREEN = "admin.licenses";

/** Tesisin lisanslı ürünleri (salt okunur): GET /identity/me/licenses. Kimlik ya da anahtar gösterilmez. */
function LicensesContent() {
  const { t } = useI18n();
  const licenses = useApiQuery("identity/me/licenses", (api) =>
    api.data<{ products: string[] }>(api.client.GET("/api/v1/identity/me/licenses", {})),
  );
  const products = licenses.data?.products ?? [];
  return (
    <Page title={t("screen.admin.licenses")} meta={licenses.data ? t("common.records", { count: products.length }) : null}>
      <ProblemAlert error={licenses.error} />
      <Section title={t("licenses.title")} flush>
        <ul className="license-list">
          {products.map((p) => (
            <li key={p}>{label(t, `licenses.product.${p}`)}</li>
          ))}
        </ul>
        {licenses.data && products.length === 0 ? <p className="muted">{t("licenses.none")}</p> : null}
      </Section>
    </Page>
  );
}

export function LicensesPage() {
  return (
    <ScreenGuard screen={SCREEN}>
      <LicensesContent />
    </ScreenGuard>
  );
}
