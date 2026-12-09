import type { ReportCode } from "../api/reportCenterService";

/** Rapor kodu → rapor ekran kodu (Identity ScreenCatalog). Yalnız menüde görülebilen raporlar listelenir. */
export const REPORT_SCREEN: Record<ReportCode, string> = {
  cage: "report.cage",
  "drop-hold": "report.cage",
  "table-performance": "report.live",
  "slot-performance": "report.slot",
  "player-value": "report.player",
  host: "report.host",
  fnb: "report.fnb",
  accounting: "report.accounting",
  hr: "report.hr",
  reconciliation: "report.reconciliation",
  "hotel-arrivals": "report.hotel",
  "hotel-departures": "report.hotel",
  "hotel-occupancy": "report.hotel",
  "hotel-revenue": "report.hotel",
  "hotel-day-end": "report.hotel",
  "hotel-revenue-mgmt": "report.hotel",
  "hotel-pickup": "report.hotel",
  "cash-threshold": "report.official",
  "official-cash": "report.official",
};

export const SCREEN_REPORT_EXPORT = "report.export";
