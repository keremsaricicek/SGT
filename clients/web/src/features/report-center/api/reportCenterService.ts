import type { Schemas, SgtApi } from "@/shared/api/client";

export const REPORT_CODES = ["cage", "drop-hold", "table-performance", "slot-performance", "player-value", "host", "fnb", "accounting", "hr", "reconciliation", "hotel-arrivals", "hotel-departures", "hotel-occupancy", "hotel-revenue", "hotel-day-end", "hotel-revenue-mgmt", "hotel-pickup", "cash-threshold", "official-cash"] as const;
export type ReportCode = (typeof REPORT_CODES)[number];
export const EXPORT_FORMATS = ["Csv", "Xlsx", "Pdf"] as const;

export type ReportPage = Schemas["ReportPage"];
export type ExportJobView = Schemas["ExportJobView"];

export interface ReportQuery {
  readonly from: string;
  readonly to: string;
  readonly page: number;
  readonly pageSize: number;
}

/** Rapor merkezi: seçilen raporun tarih aralıklı sayfası, dışa aktarım isteği, iş durumu ve indirme. */
export interface ReportCenterService {
  report(code: ReportCode, query: ReportQuery): Promise<ReportPage>;
  requestExport(body: Schemas["ExportRequest"]): Promise<void>;
  exportJob(jobId: string): Promise<ExportJobView>;
  downloadExport(jobId: string): Promise<Blob>;
}

export function createReportCenterService(api: SgtApi): ReportCenterService {
  const { client } = api;
  return {
    report(code, { from, to, page, pageSize }) {
      const query = { from, to, page, pageSize };
      // Her rapor kendi sözleşme yolunda; kod dizgisi yalnızca REPORT_CODES'tan gelir.
      switch (code) {
        case "cage":
          return api.data<ReportPage>(client.GET("/api/v1/reports/cage", { params: { query } }));
        case "drop-hold":
          return api.data<ReportPage>(client.GET("/api/v1/reports/drop-hold", { params: { query } }));
        case "table-performance":
          return api.data<ReportPage>(client.GET("/api/v1/reports/table-performance", { params: { query } }));
        case "slot-performance":
          return api.data<ReportPage>(client.GET("/api/v1/reports/slot-performance", { params: { query } }));
        case "player-value":
          return api.data<ReportPage>(client.GET("/api/v1/reports/player-value", { params: { query } }));
        case "host":
          return api.data<ReportPage>(client.GET("/api/v1/reports/host", { params: { query } }));
        case "fnb":
          return api.data<ReportPage>(client.GET("/api/v1/reports/fnb", { params: { query } }));
        case "accounting":
          return api.data<ReportPage>(client.GET("/api/v1/reports/accounting", { params: { query } }));
        case "hr":
          return api.data<ReportPage>(client.GET("/api/v1/reports/hr", { params: { query } }));
        case "reconciliation":
          return api.data<ReportPage>(client.GET("/api/v1/reports/reconciliation", { params: { query } }));
        case "hotel-arrivals":
          return api.data<ReportPage>(client.GET("/api/v1/reports/hotel-arrivals", { params: { query } }));
        case "hotel-departures":
          return api.data<ReportPage>(client.GET("/api/v1/reports/hotel-departures", { params: { query } }));
        case "hotel-occupancy":
          return api.data<ReportPage>(client.GET("/api/v1/reports/hotel-occupancy", { params: { query } }));
        case "hotel-revenue":
          return api.data<ReportPage>(client.GET("/api/v1/reports/hotel-revenue", { params: { query } }));
        case "hotel-day-end":
          return api.data<ReportPage>(client.GET("/api/v1/reports/hotel-day-end", { params: { query } }));
        case "hotel-revenue-mgmt":
          return api.data<ReportPage>(client.GET("/api/v1/reports/hotel-revenue-mgmt", { params: { query } }));
        case "hotel-pickup":
          return api.data<ReportPage>(client.GET("/api/v1/reports/hotel-pickup", { params: { query } }));
        case "cash-threshold":
          return api.data<ReportPage>(client.GET("/api/v1/reports/cash-threshold", { params: { query } }));
        case "official-cash":
          return api.data<ReportPage>(client.GET("/api/v1/reports/official-cash", { params: { query } }));
      }
    },
    requestExport: (body) => api.done(client.POST("/api/v1/reports/exports", { body })),
    exportJob: (jobId) => api.data<ExportJobView>(client.GET("/api/v1/reports/exports/{jobId}", { params: { path: { jobId } } })),
    async downloadExport(jobId) {
      const result = await client.GET("/api/v1/reports/exports/{jobId}/download", {
        params: { path: { jobId } },
        parseAs: "blob",
      });
      if (result.error || !result.data) throw new Error("download");
      return result.data as Blob;
    },
  };
}
