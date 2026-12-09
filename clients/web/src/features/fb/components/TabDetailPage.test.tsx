import { render, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { TabDetailPage, toPayments } from "./TabDetailPage";

const TAB_ID = "11111111-1111-4111-8111-111111111111";
const LINE_1 = "22222222-2222-4222-8222-222222222222";
const LINE_2 = "33333333-3333-4333-8333-333333333333";
const PLAYER = "44444444-4444-4444-8444-444444444444";

const TAB = {
  id: TAB_ID,
  outletId: "55555555-5555-4555-8555-555555555555",
  place: "Masa 7",
  currency: "TRY",
  playerId: null,
  status: "Open",
  openedAt: "2026-12-04T10:00:00Z",
  closedAt: null,
  total: 170,
  taxTotal: 15.45,
  lines: [
    { id: LINE_1, menuItemId: PLAYER, name: "Sentetik kahve", quantity: 2, unitPrice: 50, taxRatePercent: 10, total: 100, taxAmount: 9.09, reversesLineId: null },
    { id: LINE_2, menuItemId: PLAYER, name: "Sentetik tatlı", quantity: 1, unitPrice: 70, taxRatePercent: 10, total: 70, taxAmount: 6.36, reversesLineId: null },
  ],
  voidRequests: [{ id: "66666666-6666-4666-8666-666666666666", lineId: LINE_2, note: "Müşteri vazgeçti", status: "Pending", requestedBy: PLAYER, decidedBy: null }],
  payments: [],
};

function fake() {
  return fakeFetch([{ method: "GET", path: `/api/v1/fb/tabs/${TAB_ID}`, body: TAB }]);
}

describe("TabDetailPage", () => {
  it("yetkiye göre iptal isteği ve dört göz kararı düğmelerini gösterir; bekleyen iptalli kalemde yeni istek çıkmaz", async () => {
    const menu = [{ screen: "fb.tabs", actions: ["view", "void_request", "void_approve", "close"] }];
    render(<TabDetailPage tabId={TAB_ID} />, { wrapper: testWrapper(fake().fetch, menu) });
    await waitFor(() => expect(screen.getByText("Sentetik kahve")).toBeTruthy());
    const lines = screen.getByRole("table", { name: "Kalemler" });
    expect(within(lines).getAllByRole("button", { name: "İptal iste" })).toHaveLength(1);
    expect(within(lines).getByText("İptal onayda")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Kararı kaydet" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "Adisyonu kapat" })).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Kalem ekle" })).toBeNull();
  });

  it("karar yetkisi yoksa karar düğmesi çıkmaz; yetkisiz kullanıcı ekranı göremez", async () => {
    const menu = [{ screen: "fb.tabs", actions: ["view"] }];
    const { unmount } = render(<TabDetailPage tabId={TAB_ID} />, { wrapper: testWrapper(fake().fetch, menu) });
    await waitFor(() => expect(screen.getByText("Sentetik kahve")).toBeTruthy());
    expect(screen.queryByRole("button", { name: "Kararı kaydet" })).toBeNull();
    expect(screen.queryByRole("button", { name: "İptal iste" })).toBeNull();
    unmount();
    const none = fake();
    render(<TabDetailPage tabId={TAB_ID} />, { wrapper: testWrapper(none.fetch, []) });
    expect(screen.getByText("Bu ekranı görme yetkiniz yok.")).toBeTruthy();
    expect(none.requests).toHaveLength(0);
  });
});

describe("toPayments", () => {
  const row = { paymentId: LINE_1, method: "Cash", amount: "100,50", playerId: "", roomReference: "" };

  it("nakit satırı oyuncusuz, virgüllü tutarı noktaya çevirerek kurar", () => {
    expect(toPayments([row])).toEqual([{ paymentId: LINE_1, method: "Cash", amount: "100.50", playerId: null, roomReference: null }]);
  });

  it("comp oyuncu, oda hesabı oda bilgisi ister; geçersiz tutar ya da boş liste reddedilir", () => {
    expect(toPayments([{ ...row, method: "Comp" }])).toBeNull();
    expect(toPayments([{ ...row, method: "Comp", playerId: PLAYER }])?.[0]).toMatchObject({ method: "Comp", playerId: PLAYER });
    expect(toPayments([{ ...row, method: "RoomCharge" }])).toBeNull();
    expect(toPayments([{ ...row, method: "RoomCharge", roomReference: "204" }])?.[0]).toMatchObject({ roomReference: "204", playerId: null });
    expect(toPayments([{ ...row, amount: "0" }])).toBeNull();
    expect(toPayments([])).toBeNull();
  });
});
