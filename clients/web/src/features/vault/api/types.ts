import type { Schemas } from "@/shared/api/client";

/** Ana kasa ve çekmece devri tipleri (Spec 015, 016); sözleşmeden üretilir. */
export type VaultStock = Schemas["VaultStock"];
export type VaultConsistency = Schemas["VaultConsistency"];
export type VaultOperation = Schemas["VaultOperationView"];
export type VaultOperationPage = Schemas["VaultOperationPage"];
export type VaultLine = Schemas["VaultLineView"];
export type VaultExternalInput = Schemas["VaultExternalRequest"];
export type VaultTransferInput = Schemas["VaultTransferRequest"];
export type DrawerAmount = Schemas["DrawerAmount"];
export type ShiftSummary = Schemas["ShiftSummary"];

export type VaultKind = "ExternalIn" | "ExternalOut" | "Count" | "DrawerIssue" | "DrawerReturn";
export const EXTERNAL_KINDS: readonly VaultKind[] = ["ExternalIn", "ExternalOut", "Count"];
export const TRANSFER_KINDS: readonly VaultKind[] = ["DrawerIssue", "DrawerReturn"];
export const DECISION_STATUSES = ["Pending", "Approved", "Rejected"] as const;
