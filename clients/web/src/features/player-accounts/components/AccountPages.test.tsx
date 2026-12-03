import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { AccountPage } from "./AccountPage";
import { RejectedHandsPage } from "./RejectedHandsPage";

const PID = "11111111-1111-4111-8111-111111111111";
const TX = "22222222-2222-4222-8222-222222222222";

describe("AccountPage", () => {
  const tx = {
    id: TX, playerId: PID, kind: "Discount", status: "Pending", instrument: "Cash", currency: "TRY", amount: 100,
    shiftId: null, tableCode: null, note: "Sentetik", requestedAt: "2026-12-03T09:00:00Z", requestedBy: PID,
    decidedBy: null, decidedAt: null, secondApprovalRequired: true, discountPercent: null, lossBase: null,
  };
  const routes = () =>
    fakeFetch([
      { method: "GET", path: `/api/v1/player-accounts/${PID}`, body: { playerId: PID, balances: [{ instrument: "Chips", currency: "TRY", amount: 750 }] } },
      { method: "GET", path: `/api/v1/player-accounts/${PID}/transactions`, body: { items: [tx], nextCursor: null } },
      { method: "GET", path: "/api/v1/cage/shifts/mine", status: 204 },
    ]);

  it("discount kararını yalnızca onay yetkisi olana gösterir", async () => {
    const withRight = [{ screen: "account.player", actions: ["view"] }, { screen: "account.discount", actions: ["view", "approve"] }];
    const { unmount } = render(<AccountPage playerId={PID} />, { wrapper: testWrapper(routes().fetch, withRight) });
    await waitFor(() => expect(screen.getByText("Sentetik")).toBeTruthy());
    expect(screen.getByRole("button", { name: "Kararı kaydet" })).toBeTruthy();
    unmount();

    render(<AccountPage playerId={PID} />, { wrapper: testWrapper(routes().fetch, [{ screen: "account.player", actions: ["view"] }]) });
    await waitFor(() => expect(screen.getByText("Sentetik")).toBeTruthy());
    expect(screen.queryByRole("button", { name: "Kararı kaydet" })).toBeNull();
  });

  it("buy-in penceresi açık vardiya yoksa uyarı gösterir ve gerekçe olmadan göndermez", async () => {
    const fake = routes();
    const menu = [{ screen: "account.player", actions: ["view"] }, { screen: "account.buyin", actions: ["view", "record"] }];
    render(<AccountPage playerId={PID} />, { wrapper: testWrapper(fake.fetch, menu) });
    await waitFor(() => expect(screen.getByText("Açık vardiyanız yok; bu işlem için önce vardiya açılmalıdır.")).toBeTruthy());
    fireEvent.click(screen.getByRole("button", { name: "Buy-in" }));
    const submit = await screen.findAllByRole("button", { name: "Buy-in" });
    fireEvent.click(submit[submit.length - 1]!);
    await waitFor(() => expect(screen.getByText("Gerekçe kodu zorunludur.")).toBeTruthy());
    expect(fake.requests.some((r) => r.method === "POST")).toBe(false);
  });
});

describe("RejectedHandsPage", () => {
  it("yeniden uygulanabilir kaydı listeler ve yetkiliye düğme verir", async () => {
    const hand = {
      requestId: TX, playerId: PID, tableCode: "BJ-01", currency: "TRY", chipDelta: 250, errorCode: "TableInsufficient",
      status: "Retryable", occurredAt: "2026-12-03T09:00:00Z", rejectedAt: "2026-12-03T09:00:01Z", resolvedAt: null, resolvedBy: null,
    };
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/player-accounts/rejected-hands", body: { items: [hand], nextCursor: null } }]);
    const menu = [{ screen: "account.handrejects", actions: ["view", "reapply"] }];
    render(<RejectedHandsPage />, { wrapper: testWrapper(fake.fetch, menu) });
    await waitFor(() => expect(screen.getByText("TableInsufficient")).toBeTruthy());
    expect(screen.getByRole("button", { name: "Yeniden uygula" })).toBeTruthy();
    expect(fake.requests[0]?.url.searchParams.get("status")).toBe("Retryable");
  });
});
