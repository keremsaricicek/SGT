import type { SgtApi } from "@/shared/api/client";
import type {
  ShiftSummary,
  VaultConsistency,
  VaultExternalInput,
  VaultKind,
  VaultOperationPage,
  VaultStock,
  VaultTransferInput,
} from "./types";

export interface VaultOperationFilter {
  readonly status?: string;
  /** Sunucu tek tür süzer; birden çok tür gösteren ekranlar türü istemcide ayıklar. */
  readonly kinds?: readonly VaultKind[];
  readonly cursor?: string | null;
  readonly limit?: number;
}

export const VAULT_PAGE_SIZE = 50;

/** İşlem türüne göre karar ucu grubu (Spec 015 KK7: dış, devir, sayım ayrı yetkiler). */
export function decisionGroup(kind: string): "external" | "transfers" | "counts" {
  if (kind === "Count") return "counts";
  if (kind === "DrawerIssue" || kind === "DrawerReturn") return "transfers";
  return "external";
}

/** Kararı veren yetkinin ekran kodu (eylem "approve"). */
export function decisionScreen(kind: string): string {
  const group = decisionGroup(kind);
  return group === "counts" ? "vault.count" : group === "transfers" ? "vault.transfer" : "vault.external";
}

export interface VaultService {
  stock(): Promise<VaultStock>;
  consistency(): Promise<VaultConsistency>;
  operations(filter: VaultOperationFilter): Promise<VaultOperationPage>;
  requestExternal(kind: "ExternalIn" | "ExternalOut" | "Count", body: VaultExternalInput): Promise<void>;
  requestTransfer(kind: "DrawerIssue" | "DrawerReturn", body: VaultTransferInput): Promise<void>;
  decide(kind: string, operationId: string, approve: boolean, reasonCode: string): Promise<void>;
  shift(shiftId: string): Promise<ShiftSummary>;
}

export function createVaultService(api: SgtApi): VaultService {
  const { client } = api;
  return {
    stock: () => api.data<VaultStock>(client.GET("/api/v1/vault/stock")),
    consistency: () => api.data<VaultConsistency>(client.GET("/api/v1/vault/consistency")),
    operations: ({ status, kinds, cursor, limit }) =>
      api.data<VaultOperationPage>(
        client.GET("/api/v1/vault/operations", {
          params: {
            query: {
              ...(status ? { status } : {}),
              ...(kinds && kinds.length === 1 ? { kind: kinds[0] } : {}),
              ...(cursor ? { cursor } : {}),
              limit: limit ?? VAULT_PAGE_SIZE,
            },
          },
        }),
      ),
    requestExternal(kind, body) {
      const path = kind === "ExternalIn" ? "/api/v1/vault/external-in" : kind === "ExternalOut" ? "/api/v1/vault/external-out" : "/api/v1/vault/counts";
      return api.done(client.POST(path, { body }));
    },
    requestTransfer: (kind, body) =>
      api.done(client.POST(kind === "DrawerIssue" ? "/api/v1/vault/transfers/issues" : "/api/v1/vault/transfers/returns", { body })),
    decide(kind, operationId, approve, reasonCode) {
      const body = { approve, reasonCode };
      const params = { path: { operationId } };
      switch (decisionGroup(kind)) {
        case "counts":
          return api.done(client.POST("/api/v1/vault/counts/{operationId}/decision", { params, body }));
        case "transfers":
          return api.done(client.POST("/api/v1/vault/transfers/{operationId}/decision", { params, body }));
        case "external":
          return api.done(client.POST("/api/v1/vault/external/{operationId}/decision", { params, body }));
      }
    },
    shift: (shiftId) => api.data<ShiftSummary>(client.GET("/api/v1/cage/shifts/{shiftId}", { params: { path: { shiftId } } })),
  };
}
