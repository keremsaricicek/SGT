import type { Schemas, SgtApi } from "@/shared/api/client";

export type SlotMachine = Schemas["MachineSummary"];
export type SlotMachineDetail = Schemas["MachineDetail"];
export type SlotReading = Schemas["ReadingView"];
export type SlotMeters = Schemas["SlotMeters"];
export type SlotPerformance = Schemas["PerformanceReport"];
export type SlotPerformanceRow = Schemas["MachineDayPerformance"];
export type SlotCurrencyTotal = Schemas["CurrencyTotal"];
export type SlotIncident = Schemas["IncidentView"];
/**
 * Arıza türü (Slot domain enum IncidentKind). OpenAPI'de `IncidentKind` ve slot gövdesinin `OpenIncidentRequest` adı,
 * gözetim (Audit) tipleriyle çakıştığı için sözleşmeden okunamıyor; ad ayrılana kadar burada tanımlanır.
 */
export type SlotIncidentKind = "Fault" | "Maintenance";

/** Slot arıza açma gövdesi. Sözleşmede bu uç `OpenIncidentRequest` adını kullanır; o ad Audit tipine ait olduğu için cast gerekir. */
interface SlotOpenIncidentBody {
  readonly assetNumber: string;
  readonly kind: SlotIncidentKind;
  readonly description: string;
  readonly reference: string;
  readonly reasonCode: string;
}
export type SlotAlert = Schemas["AlertView"];
export type SlotCorrection = Schemas["StateCorrectionView"];
export type SlotImportReport = Schemas["ImportReport"];

/** Makine listesi sayfa boyutu (sunucu üst sınırı 200). */
export const MACHINE_PAGE = 200;
/** Güvenlik sınırı: en çok bu kadar sayfa okunur (en çok 4000 makine). */
const MACHINE_MAX_PAGES = 20;

export interface DefineMachineInput {
  readonly assetNumber: string;
  readonly location: string;
  readonly brand: string;
  readonly model: string;
  readonly denomination: string;
  readonly currency: string;
  readonly theoreticalHoldPercent: string;
}

export interface ReadingInput {
  readonly assetNumber: string;
  /** ISO 8601 (UTC). */
  readonly readAt: string;
  readonly coinIn: string;
  readonly coinOut: string;
  readonly jackpot: string;
  readonly gamesPlayed: number;
  readonly drop: string | null;
  readonly isReset: boolean;
  readonly note: string | null;
  /** İdempotency anahtarı: aynı form açılışında sabit kalır. */
  readonly reference: string;
}

export interface CorrectionInput {
  readonly assetNumber: string;
  readonly newLastReadAt: string;
  readonly coinIn: string;
  readonly coinOut: string;
  readonly jackpot: string;
  readonly gamesPlayed: number;
  readonly drop: string | null;
  readonly note: string;
  readonly reference: string;
  readonly supersedesReadings: boolean;
}

export interface AdjustmentInput {
  readonly assetNumber: string;
  /** İş günü, YYYY-MM-DD. */
  readonly businessDate: string;
  /** Fark değerleri eksi olabilir. */
  readonly coinIn: string;
  readonly coinOut: string;
  readonly jackpot: string;
  readonly gamesPlayed: number;
  readonly drop: string | null;
  readonly note: string;
  readonly reference: string;
}

export interface SlotService {
  listMachines(): Promise<SlotMachine[]>;
  machine(machineId: string): Promise<SlotMachineDetail>;
  defineMachine(input: DefineMachineInput, reasonCode: string): Promise<void>;
  enterReading(input: ReadingInput, reasonCode: string): Promise<void>;
  recordAdjustment(input: AdjustmentInput, reasonCode: string): Promise<void>;
  importCsv(csv: string, reasonCode: string): Promise<SlotImportReport>;
  performance(from: string, to: string, machineId: string | null): Promise<SlotPerformance>;
  incidents(openOnly: boolean, machineId: string | null): Promise<SlotIncident[]>;
  openIncident(assetNumber: string, kind: SlotIncidentKind, description: string, reference: string, reasonCode: string): Promise<void>;
  closeIncident(incidentId: string, resolution: string, reasonCode: string): Promise<void>;
  alerts(openOnly: boolean): Promise<SlotAlert[]>;
  acknowledgeAlert(alertId: string, reasonCode: string): Promise<void>;
  corrections(): Promise<SlotCorrection[]>;
  requestCorrection(input: CorrectionInput, reasonCode: string): Promise<void>;
  decideCorrection(correctionId: string, approve: boolean, reasonCode: string): Promise<void>;
}

export function createSlotService(api: SgtApi): SlotService {
  const { client } = api;
  const path = (id: string) => ({ params: { path: { incidentId: id } } });
  return {
    async listMachines() {
      const all: SlotMachine[] = [];
      for (let page = 0; page < MACHINE_MAX_PAGES; page += 1) {
        const items = await api.data<SlotMachine[]>(
          client.GET("/api/v1/slot/machines", { params: { query: { skip: page * MACHINE_PAGE, take: MACHINE_PAGE } } }),
        );
        all.push(...items);
        if (items.length < MACHINE_PAGE) break;
      }
      return all;
    },
    machine: (machineId) =>
      api.data<SlotMachineDetail>(client.GET("/api/v1/slot/machines/{machineId}", { params: { path: { machineId } } })),
    defineMachine: (input, reasonCode) =>
      api.done(client.POST("/api/v1/slot/machines", { body: { ...input, reasonCode } })),
    enterReading: (input, reasonCode) =>
      api.done(client.POST("/api/v1/slot/readings", { body: { ...input, reasonCode } })),
    recordAdjustment: (input, reasonCode) =>
      api.done(client.POST("/api/v1/slot/adjustments", { body: { ...input, reasonCode } })),
    importCsv: (csv, reasonCode) =>
      api.data<SlotImportReport>(client.POST("/api/v1/slot/readings/import", { body: { csv, reasonCode } })),
    performance: (from, to, machineId) =>
      api.data<SlotPerformance>(
        client.GET("/api/v1/slot/performance", { params: { query: { from, to, machineId: machineId ?? undefined } } }),
      ),
    incidents: (openOnly, machineId) =>
      api.data<SlotIncident[]>(
        client.GET("/api/v1/slot/incidents", { params: { query: { openOnly, machineId: machineId ?? undefined, take: 200 } } }),
      ),
    openIncident: (assetNumber, kind, description, reference, reasonCode) =>
      api.done(
        client.POST("/api/v1/slot/incidents", {
          // Gövde Slot'a ait; OpenAPI adı çakışması giderilene kadar (backend yeniden adlandırması) sözleşme tipine cast edilir.
          body: { assetNumber, kind, description, reference, reasonCode } satisfies SlotOpenIncidentBody as unknown as Schemas["OpenIncidentRequest"],
        }),
      ),
    closeIncident: (incidentId, resolution, reasonCode) =>
      api.done(client.POST("/api/v1/slot/incidents/{incidentId}/close", { ...path(incidentId), body: { resolution, reasonCode } })),
    alerts: (openOnly) =>
      api.data<SlotAlert[]>(client.GET("/api/v1/slot/alerts", { params: { query: { openOnly, take: 200 } } })),
    acknowledgeAlert: (alertId, reasonCode) =>
      api.done(client.POST("/api/v1/slot/alerts/{alertId}/acknowledge", { params: { path: { alertId } }, body: { reasonCode } })),
    corrections: () =>
      api.data<SlotCorrection[]>(client.GET("/api/v1/slot/state-corrections", { params: { query: { take: 200 } } })),
    requestCorrection: (input, reasonCode) =>
      api.done(client.POST("/api/v1/slot/state-corrections", { body: { ...input, reasonCode } })),
    decideCorrection: (correctionId, approve, reasonCode) =>
      api.done(
        client.POST("/api/v1/slot/state-corrections/{correctionId}/decide", {
          params: { path: { correctionId } },
          body: { approve, reasonCode },
        }),
      ),
  };
}
