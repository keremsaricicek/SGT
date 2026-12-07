import { render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { CodeListsPage } from "./CodeListsPage";

vi.mock("next/navigation", () => ({ useRouter: () => ({ push: () => {} }) }));

const ENTRIES = [
  { list: "VOID_REASON", code: "SYNTH_A", nameTr: "Sentetik A", nameEn: "Synthetic A", sortOrder: 1, isActive: true },
  { list: "VOID_REASON", code: "SYNTH_B", nameTr: "Sentetik B", nameEn: "Synthetic B", sortOrder: 2, isActive: false },
];

describe("kod listeleri ekranı", () => {
  it("liste ve kayıtları gösterir; yetkisi olmayan düğmeleri çıkarır", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/configuration/code-lists", body: ["VOID_REASON"] },
      { method: "GET", path: "/api/v1/configuration/code-lists/VOID_REASON", body: ENTRIES },
    ]);
    render(<CodeListsPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "admin.code_lists", actions: ["view"] }]) });
    await waitFor(() => expect(screen.getByText("Sentetik A")).toBeTruthy());
    expect(screen.getByText("İptal nedenleri")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Kayıt ekle" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Düzenle" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Pasife al" })).toBeNull();
  });

  it("yetkiyle düğmeler çıkar; pasif kayıt aktifleştirme düğmesi alır", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/configuration/code-lists", body: ["VOID_REASON"] },
      { method: "GET", path: "/api/v1/configuration/code-lists/VOID_REASON", body: ENTRIES },
    ]);
    const menu = [{ screen: "admin.code_lists", actions: ["view", "define", "edit", "deactivate"] }];
    render(<CodeListsPage />, { wrapper: testWrapper(fake.fetch, menu) });
    await waitFor(() => expect(screen.getByText("Sentetik B")).toBeTruthy());
    expect(screen.getByRole("button", { name: "Kayıt ekle" })).toBeTruthy();
    expect(screen.getAllByRole("button", { name: "Düzenle" })).toHaveLength(2);
    expect(screen.getByRole("button", { name: "Pasife al" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "Aktifleştir" })).toBeTruthy();
  });
});
