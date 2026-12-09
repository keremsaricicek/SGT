import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { TicketDecisionForm } from "./TicketDecisionForm";
import { DECISION_PATHS } from "../api/decisionLookup";

// Tüm veriler sentetiktir.
const TICKET_ID = "77777777-7777-4777-8777-777777777777";
const OWN_ID = "88888888-8888-4888-8888-888888888888";
const VOID = DECISION_PATHS.void;
const TICKET = { ticketId: TICKET_ID, validationNumber: "TK-SENTETIK-9", assetNumber: "SS-009", currency: "TRY", amount: "900", issuedAt: "2026-12-07T08:00:00Z", expiresAt: "2026-12-30T08:00:00Z", status: "VoidPending", paidAt: null, machineAsset: null, voidNote: null, issuedBy: OWN_ID };
const pending = (id: string, canDecide: boolean) => ({
  module: "Slot", kind: "TITO bilet iptali", id, summary: "Sentetik talep", requestedAt: "2026-12-07T09:00:00Z", currency: "TRY", amount: "900", decisionPath: VOID, approvePermission: "slot.tito:void_approve", canDecide,
});
const MENU = [{ screen: "slot.tito", actions: ["void_approve"] }];

describe("karar penceresi (TITO)", () => {
  it("bekleyen olmayan talep açılmaz; form ve karar düğmesi yok", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/approvals/pending", body: { items: [], nextCursor: null, unavailableModules: [] } }]);
    render(<TicketDecisionForm kind="void" ticketId={TICKET_ID} onCancel={() => {}} onDone={() => {}} />, { wrapper: testWrapper(fake.fetch, MENU) });
    await waitFor(() => expect(screen.getByText("Bu talep bekleyen durumda değil ya da karar verilemiyor.")).toBeTruthy());
    expect(document.querySelector("select")).toBeNull();
    expect(screen.queryByRole("button", { name: "Kararı kaydet" })).toBeNull();
  });

  it("kendi açtığı talebe karar penceresi açılmaz", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/approvals/pending", body: { items: [pending(TICKET_ID, false)], nextCursor: null, unavailableModules: [] } }]);
    render(<TicketDecisionForm kind="void" ticketId={TICKET_ID} onCancel={() => {}} onDone={() => {}} />, { wrapper: testWrapper(fake.fetch, MENU) });
    await waitFor(() => expect(screen.getByText("Kendi açtığınız talebe karar veremezsiniz.")).toBeTruthy());
    expect(document.querySelector("select")).toBeNull();
  });

  it("karar verilebilir talepte gerçek ayrıntı sunucudan gelir; varsayılan seçim yok, seçilmeden gönderilmez", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/approvals/pending", body: { items: [pending(TICKET_ID, true)], nextCursor: null, unavailableModules: [] } },
      { method: "GET", path: "/api/v1/slot/tito", body: [TICKET] },
      { method: "POST", path: `/api/v1/slot/tito/${TICKET_ID}/void-decision`, status: 204 },
    ]);
    render(<TicketDecisionForm kind="void" ticketId={TICKET_ID} onCancel={() => {}} onDone={() => {}} />, { wrapper: testWrapper(fake.fetch, MENU) });
    await waitFor(() => expect(screen.getByText("TK-SENTETIK-9")).toBeTruthy());
    expect(screen.getByText("Başka bir kullanıcı")).toBeTruthy();
    const select = document.querySelector("select") as HTMLSelectElement;
    expect(select.value).toBe("");
    fireEvent.click(screen.getByRole("button", { name: "Kararı kaydet" }));
    expect(fake.requests.some((r) => r.method === "POST")).toBe(false);
    fireEvent.change(select, { target: { value: "approve" } });
    fireEvent.change(document.querySelector('input[name="reasonCode"]') as HTMLInputElement, { target: { value: "CORRECTION" } });
    fireEvent.click(screen.getByRole("button", { name: "Kararı kaydet" }));
    await waitFor(() => expect(fake.requests.some((r) => r.method === "POST")).toBe(true));
    const post = fake.requests.find((r) => r.method === "POST");
    expect(post?.body).toMatchObject({ approve: true });
  });

  it("sahte özet metni ekranda görünmez; kimlik gösterilmez", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/approvals/pending", body: { items: [pending(TICKET_ID, true)], nextCursor: null, unavailableModules: [] } },
      { method: "GET", path: "/api/v1/slot/tito", body: [TICKET] },
    ]);
    render(<TicketDecisionForm kind="void" ticketId={TICKET_ID} onCancel={() => {}} onDone={() => {}} />, { wrapper: testWrapper(fake.fetch, MENU) });
    await waitFor(() => expect(screen.getByText("TK-SENTETIK-9")).toBeTruthy());
    expect(screen.queryByText("Sahte onay metni")).toBeNull();
    expect(screen.queryByText(TICKET_ID)).toBeNull();
  });
});
