import { render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { ApprovalInboxPage } from "./ApprovalInboxPage";
import { decisionHref, decisionTarget, safeSummary } from "../api/decisionTargets";

vi.mock("next/navigation", () => ({ useRouter: () => ({ push: () => {} }) }));

// Tüm veriler sentetiktir.
const TALEP_ID = "11111111-1111-4111-8111-111111111111";
const OWN_ID = "22222222-2222-4222-8222-222222222222";
const PATH = "/api/v1/slot/tito/{id}/redeem-decision";
const ITEMS = [
  { module: "Slot", kind: "TITO bilet bozdurma (eşik üstü)", id: TALEP_ID, summary: `Bilet ${TALEP_ID}`, requestedAt: "2026-12-07T09:00:00Z", currency: "TRY", amount: "7500", decisionPath: PATH, approvePermission: "cage.tito:approve", canDecide: true },
  { module: "Finance", kind: "Kripto alım", id: OWN_ID, summary: "Sentetik kripto talebi", requestedAt: "2026-12-07T10:00:00Z", currency: "USD", amount: "100", decisionPath: "/api/v1/crypto-purchases/{id}/decision", approvePermission: "crypto.purchase:approve", canDecide: false },
];

describe("ortak onay kutusu", () => {
  it("dört göz: kendi talebinde karar düğmesi yok, başkasınınkinde var; kimlik gösterilmez", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/approvals/pending", body: { items: ITEMS, nextCursor: null, unavailableModules: [] } }]);
    render(<ApprovalInboxPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "approvals.inbox", actions: [] }]) });
    await waitFor(() => expect(screen.getByText("Sentetik kripto talebi")).toBeTruthy());
    expect(screen.getByText("Kendi talebiniz")).toBeTruthy();
    expect(screen.getAllByRole("button", { name: "Karara git" })).toHaveLength(1);
    expect(screen.queryByText(TALEP_ID)).toBeNull();
    expect(screen.queryByText(OWN_ID)).toBeNull();
    expect(screen.getByText("TITO bilet bozdurma (eşik üstü)")).toBeTruthy();
  });

  it("karar bağlantısı hedef ekranı ve kimliği adres çubuğunda taşır; özetten kimlik temizlenir", () => {
    const target = decisionTarget(PATH);
    expect(target.href).toBe("/kasa/tito");
    expect(decisionHref(target, TALEP_ID, `Bilet ${TALEP_ID}`)).toBe(`/kasa/tito?karar=${TALEP_ID}&ozet=${encodeURIComponent("Bilet —")}`);
    expect(safeSummary(`x ${OWN_ID} y`)).toBe("x — y");
  });

  it("ekranı olmayan karar ucu için bağlantı üretilmez", () => {
    const target = decisionTarget("/api/v1/cage/adjustments/{id}/decision");
    expect(target.href).toBeNull();
    expect(decisionHref(target, TALEP_ID, "x")).toBeNull();
    expect(decisionTarget("/bilinmeyen/{id}").kind).toBeNull();
  });
});
