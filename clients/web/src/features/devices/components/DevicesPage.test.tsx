import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { DevicesPage } from "./DevicesPage";

const TERMINAL = "55555555-5555-4555-8555-555555555555";
const MENU = [{ screen: "live.devices", actions: ["view", "register", "rotate", "revoke"] }];

describe("DevicesPage", () => {
  it("anahtar yenilenince cihaz sırrı bir kez gösterilir ve pencere kapanınca silinir", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/floor/terminals", body: [{ terminalId: TERMINAL, code: "TAB-01", kind: "Tablet", isActive: true, registeredAt: "2026-12-01T09:00:00Z", revokedAt: null }] },
      { method: "POST", path: `/api/v1/floor/terminals/${TERMINAL}/rotate-key`, body: { terminalId: TERMINAL, deviceKey: "YENI-SIR-123" } },
    ]);
    render(<DevicesPage />, { wrapper: testWrapper(fake.fetch, MENU) });
    fireEvent.click(await screen.findByRole("button", { name: "Anahtarı yenile" }));
    fireEvent.change(await screen.findByLabelText(/Gerekçe kodu/), { target: { value: "key_lost" } });
    fireEvent.click(screen.getAllByRole("button", { name: "Anahtarı yenile" }).at(-1)!);

    expect(await screen.findByText("YENI-SIR-123")).toBeTruthy();
    expect(screen.getByRole("alert").textContent).toContain("yalnızca şimdi");
    expect(fake.requests.find((r) => r.method === "POST")?.body).toEqual({ reasonCode: "KEY_LOST" });

    fireEvent.click(screen.getByRole("button", { name: "Kopyaladım, kapat" }));
    await waitFor(() => expect(screen.queryByText("YENI-SIR-123")).toBeNull());
  });
});
