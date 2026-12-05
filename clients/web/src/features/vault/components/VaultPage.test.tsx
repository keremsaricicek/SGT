import { render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { VaultPage } from "./VaultPage";

const OP = {
  id: "44444444-4444-4444-8444-444444444444",
  kind: "ExternalIn",
  status: "Pending",
  shiftId: null,
  lines: [{ instrument: "Cash", currency: "TRY", amount: 5000 }],
  note: "Sentetik giriş",
  requestedAt: "2026-12-03T09:00:00Z",
  requestedBy: "55555555-5555-4555-8555-555555555555",
  decidedBy: null,
  decidedAt: null,
  secondApprovalRequired: true,
  countResults: [],
};

function routes() {
  return fakeFetch([
    { method: "GET", path: "/api/v1/vault/stock", body: { balances: [{ instrument: "Cash", currency: "TRY", amount: 5000 }] } },
    { method: "GET", path: "/api/v1/vault/consistency", body: { consistent: true, checkedAt: "2026-12-03T10:00:00Z", lines: [] } },
    { method: "GET", path: "/api/v1/vault/operations", body: { items: [OP], nextCursor: null } },
  ]);
}

describe("VaultPage", () => {
  it("yetkiye göre istek ve karar düğmelerini gösterir", async () => {
    const fake = routes();
    const menu = [
      { screen: "vault.stock", actions: ["view"] },
      { screen: "vault.external", actions: ["view", "request", "approve"] },
    ];
    const Wrapper = testWrapper(fake.fetch, menu);
    render(<VaultPage />, { wrapper: Wrapper });
    await waitFor(() => expect(screen.getByText("Sentetik giriş")).toBeTruthy());
    expect(screen.getAllByRole("button", { name: "Dış giriş" }).length).toBeGreaterThan(0);
    expect(screen.queryByRole("button", { name: "Sayım" })).toBeNull();
    expect(screen.getByRole("button", { name: "Kararı kaydet" })).toBeTruthy();
    expect(screen.getByText("Tutarlı")).toBeTruthy();
  });

  it("yetkisiz kullanıcıya ekran yerine uyarı gösterir", () => {
    const fake = routes();
    render(<VaultPage />, { wrapper: testWrapper(fake.fetch, []) });
    expect(screen.getByText("Bu ekranı görme yetkiniz yok.")).toBeTruthy();
    expect(fake.requests).toHaveLength(0);
  });

  it("karar yetkisi yoksa karar düğmesi çıkmaz", async () => {
    const fake = routes();
    const menu = [{ screen: "vault.stock", actions: ["view"] }];
    render(<VaultPage />, { wrapper: testWrapper(fake.fetch, menu) });
    await waitFor(() => expect(screen.getByText("Sentetik giriş")).toBeTruthy());
    expect(screen.queryByRole("button", { name: "Kararı kaydet" })).toBeNull();
  });
});
