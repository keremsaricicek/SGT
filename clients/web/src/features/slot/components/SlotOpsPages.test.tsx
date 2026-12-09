import { render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { CageHandpayPage } from "./CageHandpayPage";
import { DropCountPage } from "./DropCountPage";
import { IntegrationPage } from "./IntegrationPage";
import { JackpotPage } from "./JackpotPage";
import { SessionsPage } from "./SessionsPage";

vi.mock("next/navigation", () => ({ useRouter: () => ({ push: () => {} }) }));

// Tüm veriler sentetiktir. Kimlikler ekranda görünmemelidir.
const MACHINE_ID = "33333333-3333-4333-8333-333333333333";
const PLAYER_ID = "66666666-6666-4666-8666-666666666666";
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
    lastReadAt: null,
    lastMeters: null,
  },
];
const HANDPAY = {
  handpayId: "77777777-7777-4777-8777-777777777777",
  assetNumber: "SS-001",
  kind: "Jackpot",
  currency: "TRY",
  grossAmount: "5000",
  taxPercent: "10",
  taxAmount: "500",
  netAmount: "4500",
  playerId: null,
  occurredAt: "2026-12-06T10:00:00Z",
  note: "Sentetik jackpot",
  status: "Pending",
  requestedAt: "2026-12-06T10:05:00Z",
  requestedBy: "88888888-8888-4888-8888-888888888888",
  decidedAt: null,
  paidAt: null,
};
const COUNTS = [
  { countId: "a1111111-1111-4111-8111-111111111111", assetNumber: "SS-001", currency: "TRY", businessDate: "2026-12-06", counted: "100", meterDrop: "90", meterDelta: "90", variance: "10", overThreshold: true, isReversed: false, note: "", countedAt: "2026-12-06T20:00:00Z" },
  { countId: "a2222222-2222-4222-8222-222222222222", assetNumber: "SS-001", currency: "TRY", businessDate: "2026-12-05", counted: "50", meterDrop: "50", meterDelta: "50", variance: "0.00", overThreshold: false, isReversed: false, note: "", countedAt: "2026-12-05T20:00:00Z" },
];
const SESSION = {
  sessionId: "99999999-9999-4999-8999-999999999999",
  playerId: PLAYER_ID,
  assetNumber: "SS-001",
  currency: "TRY",
  startedAt: "2026-12-06T09:00:00Z",
  endedAt: null,
  coinIn: "120",
  coinOut: "80",
  jackpot: "0",
  gamesPlayed: 15,
  theoreticalWin: "3.2",
};
const PLAYER = { playerId: PLAYER_ID, playerNumber: "P-0042", firstName: "Ali", lastName: "Sentetik" };

describe("S Slot ve kasa el ödemesi ekranları", () => {
  it("jackpot: makine varlık numarasını gösterir, kimlik göstermez, kayıt düğmesini yetkiye göre açar", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/slot/machines", body: MACHINES },
      { method: "GET", path: "/api/v1/slot/handpays", body: [HANDPAY] },
    ]);
    const menu = [{ screen: "slot.jackpot", actions: ["view", "record", "approve"] }];
    render(<JackpotPage />, { wrapper: testWrapper(fake.fetch, menu) });
    await waitFor(() => expect(screen.getByText("SS-001")).toBeTruthy());
    expect(screen.queryByText(HANDPAY.handpayId)).toBeNull();
    expect(screen.getByRole("button", { name: "El ödemesi kaydet" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "Kararı kaydet" })).toBeTruthy();
  });

  it("jackpot: onay ve kayıt yetkisi yoksa düğmeler çıkmaz", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/slot/machines", body: MACHINES },
      { method: "GET", path: "/api/v1/slot/handpays", body: [HANDPAY] },
    ]);
    render(<JackpotPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "slot.jackpot", actions: ["view"] }]) });
    await waitFor(() => expect(screen.getByText("SS-001")).toBeTruthy());
    expect(screen.queryByRole("button", { name: "El ödemesi kaydet" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Kararı kaydet" })).toBeNull();
  });

  it("sayım odası: varyansı sıfır olan sayımlar fark listesinde gizlenir", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/slot/machines", body: MACHINES },
      { method: "GET", path: "/api/v1/slot/drop-counts", body: COUNTS },
      { method: "GET", path: "/api/v1/slot/drop-count-reversals", body: [] },
    ]);
    render(<DropCountPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "slot.drop_count", actions: ["view", "count", "request_reversal"] }]) });
    await waitFor(() => expect(screen.getAllByText("SS-001").length).toBeGreaterThan(0));
    expect(screen.getByRole("button", { name: "Ters kayıt talebi" })).toBeTruthy();
    expect(screen.getByText("Eşik aşıldı")).toBeTruthy();
    // Yalnız farklılar açıkken tek satır (fark 10) kalır: iki satırın tarihi farklıdır.
    expect(screen.queryByText("5 Ara 2026")).toBeNull();
  });

  it("oyuncu oturumu: açık oturumda oyuncu etiketi görünür, kimlik görünmez, kart çıkar yetkiye bağlı", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/slot/sessions", body: [SESSION] },
      { method: "GET", path: `/api/v1/players/${PLAYER_ID}`, body: PLAYER },
    ]);
    render(<SessionsPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "slot.sessions", actions: ["view", "card_in", "card_out"] }]) });
    await waitFor(() => expect(screen.getByText("P-0042 · Sentetik Ali")).toBeTruthy());
    expect(screen.queryByText(PLAYER_ID)).toBeNull();
    expect(screen.getByRole("button", { name: "Kart çıkar" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "Kart tak" })).toBeTruthy();
  });

  it("entegrasyon: eşleme listesi varlık numarasını gösterir, ekle düğmesi yalnız map yetkisiyle açılır", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/slot/machines", body: MACHINES },
      { method: "GET", path: "/api/v1/slot/integration/vendor-mappings", body: [{ source: "Nexio", vendorMachineId: "NX-17", assetNumber: "SS-001", mappedAt: "2026-12-06T08:00:00Z" }] },
    ]);
    render(<IntegrationPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "slot.integration", actions: ["view"] }]) });
    await waitFor(() => expect(screen.getByText("NX-17")).toBeTruthy());
    expect(screen.getByText("SS-001")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Eşleme ekle" })).toBeNull();
  });

  it("kasa el ödemesi: bekleyen kayıtlar listelenir ve öde düğmesi yetkiye bağlıdır", async () => {
    const payout = { id: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", kind: "Handpay", sourceId: HANDPAY.handpayId, currency: "TRY", amount: "4500", status: "Pending", method: null, errorCode: null, shiftId: null, occurredAt: "2026-12-06T10:00:00Z", receivedAt: "2026-12-06T10:01:00Z", resolvedAt: null };
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/handpay-payouts", body: { items: [payout], nextCursor: null } }]);
    render(<CageHandpayPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "cage.handpay", actions: ["view", "pay"] }]) });
    await waitFor(() => expect(screen.getByRole("button", { name: "Öde" })).toBeTruthy());
    expect(screen.queryByText(payout.id)).toBeNull();
  });
});
