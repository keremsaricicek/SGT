import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { EntryCheckPage } from "./EntryCheckPage";

describe("EntryCheckPage", () => {
  it("kartı kontrol eder ve reddedilen girişi gerekçesiyle gösterir", async () => {
    const result = { decision: "Denied", denyReason: "Restricted", warnings: ["SelfExcluded"], playerId: null, playerNumber: "P000042", firstName: null, lastName: null };
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/players/entry/settings", body: { minimumAge: 18 } },
      { method: "POST", path: "/api/v1/players/entry/check", body: result },
    ]);
    const menu = [{ screen: "player.entry", actions: ["view", "check"] }];
    render(<EntryCheckPage />, { wrapper: testWrapper(fake.fetch, menu) });
    await waitFor(() => expect(screen.getByText("Alt yaş sınırı: 18")).toBeTruthy());
    expect(screen.queryByRole("button", { name: "Alt yaş sınırı" })).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: "Girişi kontrol et" }));
    fireEvent.change(await screen.findByLabelText("Kart numarası"), { target: { value: "C-TEST-1" } });
    fireEvent.change(screen.getByLabelText("Gerekçe kodu"), { target: { value: "door_check" } });
    const buttons = screen.getAllByRole("button", { name: "Girişi kontrol et" });
    fireEvent.click(buttons[buttons.length - 1]!);

    await waitFor(() => expect(screen.getByText("Giremez")).toBeTruthy());
    expect(screen.getByText(/Kısıtlı oyuncu/)).toBeTruthy();
    expect(screen.getByText("P000042")).toBeTruthy();
    const post = fake.requests.find((r) => r.method === "POST");
    expect(post?.body).toEqual({ cardNumber: "C-TEST-1", readFromDevice: false, reasonCode: "DOOR_CHECK" });
  });
});
