import { render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { SlotInventoryPage } from "./SlotInventoryPage";
import { SlotMetersPage } from "./SlotMetersPage";
import { SlotCorrectionsPage } from "./SlotCorrectionsPage";

vi.mock("next/navigation", () => ({ useRouter: () => ({ push: () => {} }) }));

const MACHINE_ID = "33333333-3333-4333-8333-333333333333";
const MACHINES = [
  {
    machineId: MACHINE_ID,
    assetNumber: "SS-001",
    location: "Salon A",
    brand: "Aristocrat",
    model: "Dragon",
    denomination: "0.25",
    currency: "TRY",
    theoreticalHoldPercent: "8",
    lastReadAt: "2026-12-05T09:00:00Z",
    lastMeters: { coinIn: "1250.5", coinOut: "300", jackpot: "0", gamesPlayed: 120, drop: "40", machineWin: "950.5", isValid: true },
  },
];

const CORRECTION = {
  correctionId: "44444444-4444-4444-8444-444444444444",
  machineId: MACHINE_ID,
  assetNumber: "SS-001",
  currentLastReadAt: "2026-12-05T09:00:00Z",
  currentMeters: { coinIn: "1250.5", coinOut: "300", jackpot: "0", gamesPlayed: 120, drop: "40" },
  proposedLastReadAt: "2026-12-05T08:00:00Z",
  proposedMeters: { coinIn: "1200", coinOut: "280", jackpot: "0", gamesPlayed: 110, drop: "40" },
  supersedesReadings: false,
  isStale: false,
  note: "Sentetik düzeltme",
  requestedAt: "2026-12-05T09:30:00Z",
  expiresAt: "2026-12-06T09:30:00Z",
  requestedBy: "55555555-5555-4555-8555-555555555555",
};

describe("S Slot ekranları", () => {
  it("makineleri varlık numarasıyla gösterir, iç kimlik göstermez ve tanımla düğmesini yetkiye göre açar", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/slot/machines", body: MACHINES },
    ]);
    const menu = [{ screen: "slot.inventory", actions: ["view", "define"] }];
    render(<SlotInventoryPage />, { wrapper: testWrapper(fake.fetch, menu) });
    await waitFor(() => expect(screen.getByText("SS-001")).toBeTruthy());
    expect(screen.getByText("Salon A")).toBeTruthy();
    expect(screen.queryByText(MACHINE_ID)).toBeNull();
    expect(screen.getByRole("button", { name: "Makine tanımla" })).toBeTruthy();
  });

  it("tanımla yetkisi yoksa düğme çıkmaz", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/slot/machines", body: MACHINES }]);
    const menu = [{ screen: "slot.inventory", actions: ["view"] }];
    render(<SlotInventoryPage />, { wrapper: testWrapper(fake.fetch, menu) });
    await waitFor(() => expect(screen.getByText("SS-001")).toBeTruthy());
    expect(screen.queryByRole("button", { name: "Makine tanımla" })).toBeNull();
  });

  it("durum düzeltme listesinde mevcut ve önerilen durumu yan yana gösterir", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/slot/machines", body: MACHINES },
      { method: "GET", path: "/api/v1/slot/state-corrections", body: [CORRECTION] },
    ]);
    const menu = [{ screen: "slot.inventory", actions: ["view", "request_correction", "approve_correction"] }];
    render(<SlotCorrectionsPage />, { wrapper: testWrapper(fake.fetch, menu) });
    await waitFor(() => expect(screen.getByText("SS-001")).toBeTruthy());
    expect(screen.getByRole("button", { name: "Karar ver" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "Talep oluştur" })).toBeTruthy();
    expect(screen.queryByText(CORRECTION.correctionId)).toBeNull();
  });

  it("düzeltme düğmesi yalnız adjust yetkisiyle çıkar", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/slot/machines", body: MACHINES }]);
    const withAdjust = render(<SlotMetersPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "slot.meters", actions: ["view", "adjust"] }]) });
    await waitFor(() => expect(screen.getByText("SS-001")).toBeTruthy());
    expect(screen.getByRole("button", { name: "Düzeltme" })).toBeTruthy();
    withAdjust.unmount();
    render(<SlotMetersPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "slot.meters", actions: ["view", "enter"] }]) });
    await waitFor(() => expect(screen.getByText("SS-001")).toBeTruthy());
    expect(screen.queryByRole("button", { name: "Düzeltme" })).toBeNull();
  });
});
