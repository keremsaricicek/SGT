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
};

export const SCREEN_REPORT_EXPORT = "report.export";
