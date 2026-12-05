import type { Schemas, SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";
import type {
  Account,
  BalanceSheet,
  IncomeStatement,
  Journal,
  JournalSummary,
  Mapping,
  MappingProposal,
  Period,
  ReprocessSummary,
  Reversal,
  SeedResult,
  SourceKey,
  SuspenseItem,
  TrialBalance,
} from "./types";

export const ACCOUNTING_PAGE_SIZE = 50;

const SCALE = 6;

function toScaled(value: string): bigint | null {
  const normalized = value.trim().replace(",", ".");
  const match = /^(\d+)(?:\.(\d+))?$/.exec(normalized);
  if (!match || (match[2]?.length ?? 0) > SCALE) return null;
  return BigInt(match[1] + (match[2] ?? "").padEnd(SCALE, "0"));
}

function fromScaled(value: bigint): string {
  const text = value.toString().padStart(SCALE + 1, "0");
  const whole = text.slice(0, -SCALE);
  const fraction = text.slice(-SCALE).replace(/0+$/, "").padEnd(2, "0");
  return `${whole}.${fraction}`;
}

export interface CurrencyBalance {
  readonly currency: string;
  readonly debit: string;
  readonly credit: string;
  readonly balanced: boolean;
}

/**
 * Yevmiye formundaki ön denge göstergesi: para birimi bazında borç/alacak toplamı. Tam sayı (bigint) ile toplanır, float kullanılmaz.
 * Karar yine sunucudadır (Spec 034); bu yalnızca kullanıcıya erken uyarıdır. Geçersiz tutar varsa null.
 */
export function journalBalance(lines: readonly { currency: string; side: string; amount: string; accountCode?: string }[]): CurrencyBalance[] | null {
  const totals = new Map<string, { debit: bigint; credit: bigint }>();
  for (const line of lines) {
    const amount = toScaled(line.amount);
    if (amount === null || amount === 0n) return null;
    const entry = totals.get(line.currency) ?? { debit: 0n, credit: 0n };
    if (line.side === "Debit") entry.debit += amount;
    else entry.credit += amount;
    totals.set(line.currency, entry);
  }
  return [...totals.entries()].map(([currency, t]) => ({
    currency,
    debit: fromScaled(t.debit),
    credit: fromScaled(t.credit),
    balanced: t.debit === t.credit,
  }));
}

export interface JournalFilter {
  readonly from?: string;
  readonly to?: string;
  readonly accountCode?: string;
  readonly cursor?: string | null;
}

interface PagedFilter {
  readonly status?: string;
  readonly cursor?: string | null;
}

/** Muhasebe: hesap planı, yevmiye, ters kayıt, eşleme, askıdaki olaylar, dönem ve raporlar. */
export interface AccountingService {
  accounts(filter: { activeOnly?: boolean; cursor?: string | null }): Promise<CursorPage<Account>>;
  defineAccount(body: Schemas["DefineAccountRequest"]): Promise<void>;
  deactivateAccount(code: string, reasonCode: string): Promise<void>;
  seedStandard(reasonCode: string): Promise<SeedResult>;
  journals(filter: JournalFilter): Promise<CursorPage<JournalSummary>>;
  journal(journalId: string): Promise<Journal>;
  postJournal(body: Schemas["PostJournalRequest"]): Promise<void>;
  reversals(filter: PagedFilter): Promise<CursorPage<Reversal>>;
  requestReversal(journalId: string, body: Schemas["ReversalRequestBody"]): Promise<void>;
  decideReversal(requestId: string, approve: boolean, reasonCode: string): Promise<void>;
  sourceKeys(): Promise<SourceKey[]>;
  mappings(): Promise<Mapping[]>;
  proposals(filter: PagedFilter): Promise<CursorPage<MappingProposal>>;
  proposeMapping(body: Schemas["MappingProposalRequest"]): Promise<void>;
  decideMapping(proposalId: string, approve: boolean, reasonCode: string): Promise<void>;
  suspense(filter: PagedFilter): Promise<CursorPage<SuspenseItem>>;
  reprocess(entryDate: string | null, cursor: string | null, reasonCode: string): Promise<ReprocessSummary>;
  periods(cursor: string | null): Promise<CursorPage<Period>>;
  closePeriod(year: number, month: number, requestId: string, reasonCode: string): Promise<void>;
  trialBalance(from: string, to: string): Promise<TrialBalance>;
  balanceSheet(asOf: string): Promise<BalanceSheet>;
  incomeStatement(from: string, to: string): Promise<IncomeStatement>;
}

const withStatus = (f: PagedFilter) => ({
  ...(f.status ? { status: f.status } : {}),
  ...(f.cursor ? { cursor: f.cursor } : {}),
  limit: ACCOUNTING_PAGE_SIZE,
});

export function createAccountingService(api: SgtApi): AccountingService {
  const { client } = api;
  return {
    accounts: ({ activeOnly, cursor }) =>
      api.data(
        client.GET("/api/v1/accounting/accounts", {
          params: { query: { ...(activeOnly ? { activeOnly } : {}), ...(cursor ? { cursor } : {}), limit: ACCOUNTING_PAGE_SIZE } },
        }),
      ),
    defineAccount: (body) => api.done(client.POST("/api/v1/accounting/accounts", { body })),
    deactivateAccount: (code, reasonCode) =>
      api.done(client.POST("/api/v1/accounting/accounts/{code}/deactivate", { params: { path: { code } }, body: { reasonCode } })),
    seedStandard: (reasonCode) => api.data<SeedResult>(client.POST("/api/v1/accounting/accounts/seed-standard", { body: { reasonCode } })),
    journals: ({ from, to, accountCode, cursor }) =>
      api.data(
        client.GET("/api/v1/accounting/journals", {
          params: {
            query: {
              ...(from ? { from } : {}),
              ...(to ? { to } : {}),
              ...(accountCode ? { accountCode } : {}),
              ...(cursor ? { cursor } : {}),
              limit: ACCOUNTING_PAGE_SIZE,
            },
          },
        }),
      ),
    journal: (journalId) => api.data<Journal>(client.GET("/api/v1/accounting/journals/{journalId}", { params: { path: { journalId } } })),
    postJournal: (body) => api.done(client.POST("/api/v1/accounting/journals", { body })),
    reversals: (f) => api.data(client.GET("/api/v1/accounting/reversals", { params: { query: withStatus(f) } })),
    requestReversal: (journalId, body) =>
      api.done(client.POST("/api/v1/accounting/journals/{journalId}/reversal-requests", { params: { path: { journalId } }, body })),
    decideReversal: (requestId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/accounting/reversals/{requestId}/decision", { params: { path: { requestId } }, body: { approve, reasonCode } })),
    sourceKeys: () => api.data<SourceKey[]>(client.GET("/api/v1/accounting/mappings/source-keys")),
    mappings: () => api.data<Mapping[]>(client.GET("/api/v1/accounting/mappings")),
    proposals: (f) => api.data(client.GET("/api/v1/accounting/mappings/proposals", { params: { query: withStatus(f) } })),
    proposeMapping: (body) => api.done(client.POST("/api/v1/accounting/mappings/proposals", { body })),
    decideMapping: (proposalId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/accounting/mappings/proposals/{proposalId}/decision", { params: { path: { proposalId } }, body: { approve, reasonCode } })),
    suspense: (f) => api.data(client.GET("/api/v1/accounting/suspense", { params: { query: withStatus(f) } })),
    reprocess: (entryDate, cursor, reasonCode) =>
      api.data<ReprocessSummary>(client.POST("/api/v1/accounting/suspense/reprocess", { body: { entryDate, reasonCode, cursor } })),
    periods: (cursor) =>
      api.data(client.GET("/api/v1/accounting/periods", { params: { query: { ...(cursor ? { cursor } : {}), limit: ACCOUNTING_PAGE_SIZE } } })),
    closePeriod: (year, month, requestId, reasonCode) =>
      api.done(client.POST("/api/v1/accounting/periods/{year}/{month}/close", { params: { path: { year, month } }, body: { requestId, reasonCode } })),
    trialBalance: (from, to) => api.data<TrialBalance>(client.GET("/api/v1/accounting/reports/trial-balance", { params: { query: { from, to } } })),
    balanceSheet: (asOf) => api.data<BalanceSheet>(client.GET("/api/v1/accounting/reports/balance-sheet", { params: { query: { asOf } } })),
    incomeStatement: (from, to) =>
      api.data<IncomeStatement>(client.GET("/api/v1/accounting/reports/income-statement", { params: { query: { from, to } } })),
  };
}
