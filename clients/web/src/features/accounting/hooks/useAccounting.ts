"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { ACCOUNTING_PAGE_SIZE, createAccountingService } from "../api/accountingService";
import type { Account, JournalSummary, MappingProposal, Period, Reversal, SuspenseItem } from "../api/types";

const MAX_OPTION_PAGES = 40;

export function useAccounts(activeOnly: boolean, token: number) {
  return useCursorList<Account>(`accounting/accounts?${activeOnly}#${token}`, (api, cursor) =>
    createAccountingService(api).accounts({ activeOnly, cursor }),
  );
}

/** Açılır listeler için tüm aktif hesaplar (sayfalar sırayla okunur; üst sınır ACCOUNTING_PAGE_SIZE × 40). */
export function useAccountOptions() {
  return useApiQuery("accounting/accounts/options", async (api) => {
    const service = createAccountingService(api);
    const all: Account[] = [];
    let cursor: string | null = null;
    for (let page = 0; page < MAX_OPTION_PAGES; page++) {
      const result = await service.accounts({ activeOnly: true, cursor });
      all.push(...result.items);
      cursor = result.nextCursor;
      if (cursor === null) break;
    }
    return all;
  });
}

export function useJournals(from: string, to: string, accountCode: string, token: number) {
  return useCursorList<JournalSummary>(`accounting/journals?${from}&${to}&${accountCode}#${token}`, (api, cursor) =>
    createAccountingService(api).journals({ from: from || undefined, to: to || undefined, accountCode: accountCode || undefined, cursor }),
  );
}

export function useJournal(journalId: string | null) {
  return useApiQuery(journalId ? `accounting/journals/${journalId}` : null, (api) => createAccountingService(api).journal(journalId ?? ""));
}

export function useReversals(status: string, token: number) {
  return useCursorList<Reversal>(`accounting/reversals?${status}#${token}`, (api, cursor) => createAccountingService(api).reversals({ status: status || undefined, cursor }));
}

export function useMappings() {
  return useApiQuery("accounting/mappings", (api) => createAccountingService(api).mappings());
}

export function useSourceKeys() {
  return useApiQuery("accounting/mappings/source-keys", (api) => createAccountingService(api).sourceKeys());
}

export function useProposals(status: string, token: number) {
  return useCursorList<MappingProposal>(`accounting/proposals?${status}#${token}`, (api, cursor) =>
    createAccountingService(api).proposals({ status: status || undefined, cursor }),
  );
}

export function useSuspense(status: string, token: number) {
  return useCursorList<SuspenseItem>(`accounting/suspense?${status}#${token}`, (api, cursor) => createAccountingService(api).suspense({ status: status || undefined, cursor }));
}

export function usePeriods(token: number) {
  return useCursorList<Period>(`accounting/periods#${token}`, (api, cursor) => createAccountingService(api).periods(cursor));
}

export { ACCOUNTING_PAGE_SIZE };
