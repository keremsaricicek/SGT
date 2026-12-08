import type { Schemas, SgtApi } from "@/shared/api/client";

export type DealerAssignment = Schemas["DealerAssignmentView"];
export type FloorLocation = Schemas["FloorLocationView"];
export type PlayerLocation = Schemas["PlayerLocationDto"];
export type DealerLookupItem = Schemas["EmployeeLookupItem"];
export type AssignDealerInput = Schemas["AssignDealerRequest"];

/** Dealer rotasyonu (Spec 079) ve oyuncu konumu. Dealer adayları İK arama uçundan gelir; yalnız ad ve kod gösterilir. */
export interface DealerService {
  assignments(openOnly: boolean): Promise<DealerAssignment[]>;
  assign(body: AssignDealerInput): Promise<void>;
  end(assignmentId: string, reasonCode: string): Promise<void>;
  lookupDealers(term: string): Promise<DealerLookupItem[]>;
  locations(tableId: string | null): Promise<FloorLocation[]>;
  playerLocation(playerId: string): Promise<PlayerLocation | undefined>;
}

export function createDealerService(api: SgtApi): DealerService {
  const { client } = api;
  return {
    assignments: (openOnly) =>
      api.data<DealerAssignment[]>(client.GET("/api/v1/floor/dealer-assignments", { params: { query: { openOnly, take: 100 } } })),
    assign: (body) => api.done(client.POST("/api/v1/floor/dealer-assignments", { body })),
    end: (assignmentId, reasonCode) =>
      api.done(client.POST("/api/v1/floor/dealer-assignments/{assignmentId}/end", { params: { path: { assignmentId } }, body: { reasonCode } })),
    async lookupDealers(term) {
      const page = await api.data<Schemas["PageOfEmployeeLookupItem"]>(
        client.GET("/api/v1/hr/employees/lookup", { params: { query: { q: term, limit: 20 } } }),
      );
      return page.items;
    },
    locations: (tableId) => api.data<FloorLocation[]>(client.GET("/api/v1/floor/locations", { params: { query: tableId ? { tableId } : {} } })),
    playerLocation: (playerId) =>
      api.data<PlayerLocation | undefined>(client.GET("/api/v1/floor/players/{playerId}/location", { params: { path: { playerId } } })),
  };
}
