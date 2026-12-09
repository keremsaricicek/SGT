"use client";

import Link from "next/link";
import { useState } from "react";
import { ScreenGuard, useAccess } from "@/shared/access/AccessProvider";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/ui/Button";
import { DataGrid } from "@/shared/ui/DataGrid";
import { Page, Section } from "@/shared/ui/layout";
import { ProblemAlert } from "@/shared/ui/ProblemAlert";
import { usePlayerFinder } from "../hooks/usePlayerAccounts";
import { SCREEN_ACCOUNT, SCREEN_REJECTS, SCREEN_RECONCILIATION } from "./screens";

function SearchContent() {
  const { t } = useI18n();
  const { policy } = useAccess();
  const [input, setInput] = useState("");
  const [term, setTerm] = useState("");
  const results = usePlayerFinder(term);
  return (
    <Page
      title={t("accounts.title")}
      meta={t("accounts.pickPlayer")}
      actions={
        <>
          {policy.canView(SCREEN_RECONCILIATION) ? <Link className="btn" href="/mutabakat">{t("screen.account.reconciliation")}</Link> : null}
          {policy.canView(SCREEN_REJECTS) ? <Link className="btn" href="/reddedilen-eller">{t("screen.account.handrejects")}</Link> : null}
        </>
      }
    >
      <Section>
        <form
          className="inline-form"
          role="search"
          onSubmit={(e) => {
            e.preventDefault();
            setTerm(input);
          }}
        >
          <input className="grow" type="search" aria-label={t("common.search")} placeholder={t("players.search.placeholder")} value={input} onChange={(e) => setInput(e.target.value)} />
          <Button type="submit" variant="primary" icon="search">{t("common.search")}</Button>
        </form>
      </Section>
      <ProblemAlert error={results.error} />
      {term ? (
        <Section title={t("players.results")} aside={results.data ? t("common.records", { count: results.data.length }) : null} flush>
          <DataGrid
            label={t("players.results")}
            rows={results.data}
            loading={results.loading}
            rowKey={(p) => p.playerId}
            columns={[
              { key: "number", header: t("players.number"), cell: (p) => <Link href={`/hesap/${encodeURIComponent(p.playerId)}`}>{p.playerNumber}</Link> },
              { key: "lastName", header: t("players.lastName"), cell: (p) => p.lastName },
              { key: "firstName", header: t("players.firstName"), cell: (p) => p.firstName },
              { key: "card", header: t("players.card"), cell: (p) => (p.activeCardNumber ? <code>{p.activeCardNumber}</code> : "—") },
            ]}
          />
        </Section>
      ) : null}
    </Page>
  );
}

export function AccountSearchPage() {
  return (
    <ScreenGuard screen={SCREEN_ACCOUNT}>
      <SearchContent />
    </ScreenGuard>
  );
}
