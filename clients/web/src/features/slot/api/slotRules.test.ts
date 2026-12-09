import { describe, expect, it } from "vitest";
import {
  filterMachines,
  normalizeAssetNumber,
  parseDenomination,
  parseGamesPlayed,
  parseHoldPercent,
  hasNonZeroDelta,
  parseGamesDelta,
  parseMeterAmount,
  parseMeterDelta,
  previewCsv,
  validPerformanceRange,
} from "./slotRules";

const HEADER = "asset_number,read_at,coin_in,coin_out,jackpot,games_played";

describe("S Slot form kuralları", () => {
  it("sayaç tutarı işaretsiz, en çok 2 ondalıklı; virgül kabul edilir", () => {
    expect(parseMeterAmount("1250,5")).toBe("1250.5");
    expect(parseMeterAmount("0")).toBe("0");
    expect(parseMeterAmount("-1")).toBeNull();
    expect(parseMeterAmount("1.234")).toBeNull();
    expect(parseMeterAmount("1e3")).toBeNull();
  });

  it("oyun sayısı yalnız işaretsiz tam sayıdır", () => {
    expect(parseGamesPlayed(" 120 ")).toBe(120);
    expect(parseGamesPlayed("1.5")).toBeNull();
    expect(parseGamesPlayed("-3")).toBeNull();
  });

  it("teorik hold 0–100 arası, en çok 2 ondalık", () => {
    expect(parseHoldPercent("8,25")).toBe("8.25");
    expect(parseHoldPercent("100")).toBe("100");
    expect(parseHoldPercent("100.01")).toBeNull();
    expect(parseHoldPercent("101")).toBeNull();
  });

  it("kupür sıfırdan büyük olmalıdır", () => {
    expect(parseDenomination("0.25")).toBe("0.25");
    expect(parseDenomination("0")).toBeNull();
  });

  it("makine kodu büyük harfe çevrilir ve boş kabul edilmez", () => {
    expect(normalizeAssetNumber("  ss-001 ")).toBe("SS-001");
    expect(normalizeAssetNumber("   ")).toBeNull();
    expect(normalizeAssetNumber("x".repeat(33))).toBeNull();
  });

  it("performans aralığı en çok 31 gün ve başlangıç ≤ bitiş", () => {
    expect(validPerformanceRange("2026-12-01", "2026-12-31")).toBe(true);
    expect(validPerformanceRange("2026-12-01", "2027-01-01")).toBe(false);
    expect(validPerformanceRange("2026-12-05", "2026-12-04")).toBe(false);
    expect(validPerformanceRange("", "2026-12-04")).toBe(false);
  });
});

describe("CSV önizlemesi", () => {
  it("başlık eksikse sütunları listeler", () => {
    const preview = previewCsv("asset_number,read_at\nSS-001,2026-12-05T10:00:00Z");
    expect(preview.headerProblem).toBe("missing");
    expect(preview.missingColumns).toContain("coin_in");
  });

  it("boş metinde başlık yok sayılır", () => {
    expect(previewCsv("").headerProblem).toBe("empty");
  });

  it("hatalı satırları sunucuyla aynı satır numarasıyla işaretler", () => {
    const csv = [HEADER, "SS-001,2026-12-05T10:00:00Z,100,20,0,15", "", "SS-002,yanlis,100,20,0,15", "SS-003,2026-12-05T10:00:00Z,abc,20,0,15", "SS-004,2026-12-05T10:00:00Z,100"].join("\n");
    const preview = previewCsv(csv);
    expect(preview.dataRows).toBe(4);
    expect(preview.validCount).toBe(1);
    expect(preview.errorCount).toBe(3);
    expect(preview.lines.map((l) => l.line)).toEqual([2, 4, 5, 6]);
    expect(preview.lines[1]?.problems).toContain("readAt");
    expect(preview.lines[2]?.problems).toContain("number:coin_in");
    expect(preview.lines[3]?.problems).toContain("cellCount");
  });

  it("BOM'lu başlık ve sütun sırası serbesttir", () => {
    const csv = "﻿games_played,jackpot,coin_out,coin_in,read_at,asset_number\n15,0,20,100,2026-12-05T10:00:00Z,SS-001";
    expect(previewCsv(csv).errorCount).toBe(0);
  });

  it("5000 veri satırını aşanı işaretler", () => {
    const rows = Array.from({ length: 5001 }, () => "SS-001,2026-12-05T10:00:00Z,1,1,0,1");
    expect(previewCsv([HEADER, ...rows].join("\n")).tooManyRows).toBe(true);
  });
});

describe("makine süzgeci", () => {
  const machines = [
    { assetNumber: "SS-001", location: "Salon A", brand: "Aristocrat", model: "Dragon", currency: "TRY" },
    { assetNumber: "SS-002", location: "VIP", brand: "IGT", model: "Wheel", currency: "EUR" },
  ];
  it("metinle (büyük/küçük harf duyarsız) ve para birimiyle süzer", () => {
    expect(filterMachines(machines, "vıp", "").map((m) => m.assetNumber)).toEqual(["SS-002"]);
    expect(filterMachines(machines, "", "TRY").map((m) => m.assetNumber)).toEqual(["SS-001"]);
    expect(filterMachines(machines, "igt", "TRY")).toEqual([]);
    expect(filterMachines(undefined, "", "")).toEqual([]);
  });
});

describe("düzeltme farkları", () => {
  it("eksi ve virgüllü farkı kabul eder, 3 ondalığı ve metni reddeder", () => {
    expect(parseMeterDelta("-12,5")).toBe("-12.5");
    expect(parseMeterDelta("100")).toBe("100");
    expect(parseMeterDelta("-0")).toBe("0");
    expect(parseMeterDelta("1.234")).toBeNull();
    expect(parseMeterDelta("abc")).toBeNull();
    expect(parseMeterDelta("")).toBeNull();
  });
  it("oyun sayısı farkı eksi olabilir ama tam sayı olmalı", () => {
    expect(parseGamesDelta("-3")).toBe(-3);
    expect(parseGamesDelta("2.5")).toBeNull();
  });
  it("hepsi sıfırsa geçersiz sayar", () => {
    expect(hasNonZeroDelta(["0", "0", "0", 0, null])).toBe(false);
    expect(hasNonZeroDelta(["0", "-1", "0", 0, null])).toBe(true);
  });
});
