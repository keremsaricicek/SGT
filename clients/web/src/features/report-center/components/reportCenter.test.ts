import { describe, expect, it } from "vitest";
import { REPORT_SCREEN } from "./screens";
import { validRange } from "./ReportCenterPage";
import { REPORT_CODES } from "../api/reportCenterService";

describe("rapor merkezi", () => {
  it("tarih aralığı zorunlu ve başlangıç bitişten sonra olamaz", () => {
    expect(validRange("2026-12-01", "2026-12-05")).toBe(true);
    expect(validRange("2026-12-05", "2026-12-05")).toBe(true);
    expect(validRange("2026-12-06", "2026-12-05")).toBe(false);
    expect(validRange("", "2026-12-05")).toBe(false);
  });

  it("her rapor kodunun bir ekran kodu vardır", () => {
    for (const code of REPORT_CODES) expect(REPORT_SCREEN[code]).toMatch(/^report\./);
  });
});
