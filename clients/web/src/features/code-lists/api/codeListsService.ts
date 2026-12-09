import type { Schemas, SgtApi } from "@/shared/api/client";

/** Kod listeleri (Spec 072): liste adları, kayıtlar; kod değişmez, ad ve sıra düzenlenir, pasife alınır/açılır. */
export type CodeListEntry = Schemas["CodeListEntryDto"];

export const CODE_LIST_NAMES = ["REASON_CODE", "PAYMENT_METHOD", "DOCUMENT_TYPE", "VOID_REASON", "INCIDENT_TYPE"] as const;

export const CODE_PATTERN = /^[A-Z0-9_]{1,40}$/;

export interface EntryFields {
  readonly nameTr: string;
  readonly nameEn: string;
  readonly sortOrder: number;
}

export function createCodeListsService(api: SgtApi) {
  const { client } = api;
  return {
    lists: () => api.data<string[]>(client.GET("/api/v1/configuration/code-lists")),
    entries: (list: string, includeInactive: boolean) =>
      api.data<CodeListEntry[]>(
        client.GET("/api/v1/configuration/code-lists/{list}", { params: { path: { list }, query: { includeInactive } } }),
      ),
    define: (list: string, code: string, fields: EntryFields, reasonCode: string) =>
      api.done(client.POST("/api/v1/configuration/code-lists/{list}/entries", { params: { path: { list } }, body: { code, ...fields, reasonCode } })),
    edit: (list: string, code: string, fields: EntryFields, reasonCode: string) =>
      api.done(client.PUT("/api/v1/configuration/code-lists/{list}/entries/{code}", { params: { path: { list, code } }, body: { ...fields, reasonCode } })),
    setActive: (list: string, code: string, active: boolean, reasonCode: string) =>
      api.done(
        active
          ? client.POST("/api/v1/configuration/code-lists/{list}/entries/{code}/activate", { params: { path: { list, code } }, body: { reasonCode } })
          : client.POST("/api/v1/configuration/code-lists/{list}/entries/{code}/deactivate", { params: { path: { list, code } }, body: { reasonCode } }),
      ),
  };
}
