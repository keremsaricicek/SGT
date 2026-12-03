import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { InspectorPage } from "./InspectorPage";

const TABLE = "11111111-1111-4111-8111-111111111111";
const RATING = "22222222-2222-4222-8222-222222222222";
const PLAYER = "33333333-3333-4333-8333-333333333333";

function routes() {
  return fakeFetch([
    { method: "GET", path: "/api/v1/floor/tables", body: [{ tableId: TABLE, code: "BJ-01", gameType: "Blackjack", currency: "TRY", minBet: 10, maxBet: 500, houseEdgePercent: 1, handsPerHour: 60, isOpen: true }] },
    {
      method: "GET",
      path: `/api/v1/floor/tables/${TABLE}/chips`,
      body: {
        tableId: TABLE, code: "BJ-01", currency: "TRY", isOpen: true, openingStock: 10000, houseResult: 0,
        players: [{ ratingId: RATING, seat: 3, playerId: PLAYER, playerNumber: "P000123", openingChips: 1000, chipsInFront: 900, totalWagered: 100, handCount: 1, startedAt: "2026-12-03T09:00:00Z", lastEntryAt: null }],
      },
    },
    { method: "POST", path: `/api/v1/floor/ratings/${RATING}/hands`, body: { entryId: PLAYER, handCount: 2, chipsInFront: 1050, totalBet: 150 } },
  ]);
}

describe("InspectorPage", () => {
  beforeEach(() => window.sessionStorage.clear());

  it("cihaz anahtarı olmadan koltuk düğmesi kapalıdır", async () => {
    const fake = routes();
    render(<InspectorPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "live.hands", actions: ["view", "record"] }]) });
    fireEvent.change(await screen.findByLabelText("Masa"), { target: { value: TABLE } });
    const seat = await screen.findByRole("button", { name: /P000123/ });
    expect((seat as HTMLButtonElement).disabled).toBe(true);
  });

  it("anahtarla el sonunu varsayılan gerekçeyle ve cihaz başlığıyla kaydeder", async () => {
    const fake = routes();
    render(<InspectorPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "live.hands", actions: ["view", "record"] }]) });
    fireEvent.change(await screen.findByLabelText("Masa"), { target: { value: TABLE } });
    fireEvent.change(screen.getByLabelText("Cihaz anahtarı"), { target: { value: "gizli-anahtar" } });
    fireEvent.click(await screen.findByRole("button", { name: /P000123/ }));

    fireEvent.change(await screen.findByLabelText("Bahis"), { target: { value: "50" } });
    fireEvent.change(screen.getByLabelText("Chip değişimi (tutar)"), { target: { value: "150" } });
    fireEvent.click(screen.getByRole("button", { name: "El sonunu kaydet" }));

    await waitFor(() => expect(fake.requests.some((r) => r.method === "POST")).toBe(true));
    const post = fake.requests.find((r) => r.method === "POST");
    expect(post?.headers.get("X-Terminal-Key")).toBe("gizli-anahtar");
    expect(post?.body).toMatchObject({ bet: "50", chipDelta: "150", reasonCode: "HAND_RESULT" });
  });
});
