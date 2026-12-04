import type { Schemas } from "@/shared/api/client";

/** Muhasebe tipleri (Spec 034-036); sözleşmeden üretilir. */
export type Account = Schemas["AccountView"];
export type JournalSummary = Schemas["JournalSummary"];
export type Journal = Schemas["JournalView"];
export type JournalLineInput = Schemas["JournalLineRequest"];
export type Reversal = Schemas["ReversalView"];
export type SourceKey = Schemas["SourceKeyInfo"];
export type Mapping = Schemas["MappingView"];
export type MappingProposal = Schemas["MappingProposalView"];
export type SuspenseItem = Schemas["SuspenseView"];
export type ReprocessSummary = Schemas["ReprocessSummary"];
export type Period = Schemas["PeriodView"];
export type TrialBalance = Schemas["TrialBalance"];
export type BalanceSheet = Schemas["BalanceSheet"];
export type IncomeStatement = Schemas["IncomeStatement"];
export type SeedResult = Schemas["SeedResult"];

export const ACCOUNT_KINDS = ["Asset", "Liability", "Equity", "Income", "Expense"] as const;
export const DECISION_STATUSES = ["Pending", "Approved", "Rejected"] as const;
export const SUSPENSE_STATUSES = ["Open", "Resolved"] as const;
