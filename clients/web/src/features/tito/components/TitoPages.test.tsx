import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { TitoTicketsPage } from "./TitoTicketsPage";
import { CageTitoPage } from "./CageTitoPage";
import { parseDecisionLink } from "@/shared/navigation/decisionLink";
import { parseValidityDays } from "../api/titoRules";

vi.mock("next/navigation", () => ({ useRouter: () => ({ push: () => {} }) }));

// Tüm veriler sentetiktir. Bilet kimlikleri ekranda görünmemelidir.
const TICKET_ID = "33333333-3333-4333-8333-333333333333";
const TICKETS = [
  { ticketId: TICKET_ID, validationNumber: "VAL-0001", assetNumber: "SS-001", currency: "TRY", amount: "250", issuedAt: "2026-12-07T08:00:00Z", expiresAt: "2026-12-30T08:00:00Z", status: "Issued", paidAt: null, machineAsset: null, voidNote: null, issuedBy: "44444444-4444-4444-8444-444444444444" },
  { ticketId: "55555555-5555-4555-8555-555555555555", validationNumber: "VAL-0002", assetNumber: "SS-002", currency: "TRY", amount: "900", issuedAt: "2026-12-07T08:30:00Z", expiresAt: "2026-12-30T08:30:00Z", status: "VoidPending", paidAt: null, machineAsset: null, voidNote: "Sentetik not", issuedBy: "44444444-4444-4444-8444-444444444444" },
];

describe("TITO ekranları", () => {
  it("bilet listesi: durum etiketi, kimlik yok; iptal düğmesi yalnızca yetkiyle", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/slot/tito", body: TICKETS }]);
    render(<TitoTicketsPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "slot.tito", actions: ["void"] }]) });
    await waitFor(() => expect(screen.getByText("VAL-0001")).toBeTruthy());
    expect(screen.getAllByText("Basıldı").length).toBeGreaterThan(0);
    expect(screen.getAllByText("İptal onayı bekliyor").length).toBeGreaterThan(0);
    expect(screen.queryByText(TICKET_ID)).toBeNull();
    expect(screen.getByRole("button", { name: "İptal talebi" })).toBeTruthy();
    expect(screen.queryByRole("button", { name: "İptal kararı" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Bilet bas" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Süre dolumunu çalıştır" })).toBeNull();
  });

  it("bilet listesi: iptal kararı ve üst işlemler yetkiye göre açılır", async () => {
    const pending = {
      items: [{ module: "Slot", kind: "TITO bilet iptali", id: "55555555-5555-4555-8555-555555555555", summary: "Sentetik", requestedAt: "2026-12-07T09:00:00Z", currency: "TRY", amount: "900", decisionPath: "/api/v1/slot/tito/{id}/void-decision", approvePermission: "slot.tito:void_approve", canDecide: true }],
      nextCursor: null,
      unavailableModules: [],
    };
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/slot/tito", body: TICKETS },
      { method: "GET", path: "/api/v1/approvals/pending", body: pending },
    ]);
    const menu = [{ screen: "slot.tito", actions: ["issue_manual", "machine_redeem", "expire", "void_approve"] }];
    render(<TitoTicketsPage />, { wrapper: testWrapper(fake.fetch, menu) });
    await waitFor(() => expect(screen.getByText("VAL-0002")).toBeTruthy());
    expect(screen.getByRole("button", { name: "İptal kararı" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "Bilet bas" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "Makineden bozdurma" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "Süre dolumunu çalıştır" })).toBeTruthy();
    expect(screen.queryByRole("button", { name: "İptal talebi" })).toBeNull();
  });

  it("kasa: bozdurma talebi yetkiye bağlı; nakit ödeme düğmesi yalnızca bekleyen kayıtta", async () => {
    const payout = { id: "66666666-6666-4666-8666-666666666666", kind: "TitoPayout", sourceId: TICKET_ID, currency: "TRY", amount: "250", status: "Pending", method: null, errorCode: null, shiftId: null, occurredAt: "2026-12-07T08:00:00Z", receivedAt: "2026-12-07T08:00:00Z", resolvedAt: null };
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/tito-payouts", body: { items: [payout], nextCursor: null } }]);
    render(<CageTitoPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "cage.tito", actions: ["view"] }]) });
    fireEvent.click(screen.getByRole("tab", { name: "Nakit ödeme" }));
    await waitFor(() => expect(screen.getByText("250,00")).toBeTruthy());
    expect(screen.queryByRole("button", { name: "Bozdurma talebi" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Öde" })).toBeNull();
    expect(screen.queryByText(TICKET_ID)).toBeNull();
  });

  it("karar bağlantısı yalnızca geçerli kimliği kabul eder", () => {
    expect(parseDecisionLink(`?karar=${TICKET_ID}`)).toEqual({ id: TICKET_ID });
    // Adres çubuğundaki metin (sahte özet) karar bağlantısına alınmaz.
    expect(parseDecisionLink(`?karar=${TICKET_ID}&ozet=Sahte%20onay%20metni`)).toEqual({ id: TICKET_ID });
    expect(parseDecisionLink("?karar=bozuk")).toBeNull();
    expect(parseDecisionLink("")).toBeNull();
  });

  it("geçerlilik günü kuralı", () => {
    expect(parseValidityDays("15")).toBe(15);
    expect(parseValidityDays("abc")).toBeUndefined();
  });
});
