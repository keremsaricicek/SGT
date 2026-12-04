import { render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { BalanceSheetPage } from "./BalanceSheetPage";
import { JournalPage, toJournalLines } from "./JournalPage";
import { parseOptionalRate } from "./MappingsPage";
import { ReversalsPage } from "./ReversalsPage";
import { defaultPeriod, validRange } from "./reportParts";

const ID = "22222222-2222-4222-8222-222222222222";

const SHEET = (balanced: boolean) => ({
  asOf: "2026-12-04",
  assets: [{ accountCode: "100", accountName: "Sentetik kasa", currency: "TRY", amount: 1000, tryAmount: 1000 }],
  liabilities: [],
  equity: [],
  totals: [{ currency: "TRY", assets: 1000, liabilitiesAndEquity: balanced ? 1000 : 900, netResult: 0, isBalanced: balanced }],
  assetsTry: 1000,
  liabilitiesAndEquityTry: balanced ? 1000 : 900,
  netResultTry: 0,
  isBalancedTry: balanced,
});

describe("BalanceSheetPage", () => {
  it("TRY denge göstergesini dengeli/dengesiz olarak yazar", async () => {
    const menu = [{ screen: "accounting.balance_sheet", actions: ["view"] }];
    const ok = fakeFetch([{ method: "GET", path: "/api/v1/accounting/reports/balance-sheet", body: SHEET(true) }]);
    const { unmount } = render(<BalanceSheetPage />, { wrapper: testWrapper(ok.fetch, menu) });
    await waitFor(() => expect(screen.getByText("Sentetik kasa")).toBeTruthy());
    expect(screen.getAllByText("Dengeli").length).toBeGreaterThan(0);
    expect(screen.queryByText("Dengesiz")).toBeNull();
    unmount();
    const bad = fakeFetch([{ method: "GET", path: "/api/v1/accounting/reports/balance-sheet", body: SHEET(false) }]);
    render(<BalanceSheetPage />, { wrapper: testWrapper(bad.fetch, menu) });
    await waitFor(() => expect(screen.getAllByText("Dengesiz").length).toBeGreaterThan(0));
  });
});

describe("JournalPage", () => {
  const journals = {
    items: [
      { id: ID, number: 7, entryDate: "2026-12-03", description: "Sentetik fiş", source: "Manual", sourceKey: null, reversesJournalId: null, postedAt: "2026-12-03T09:00:00Z" },
    ],
    nextCursor: null,
  };
  const routes = () =>
    fakeFetch([
      { method: "GET", path: "/api/v1/accounting/journals", body: journals },
      { method: "GET", path: "/api/v1/accounting/accounts", body: { items: [], nextCursor: null } },
    ]);

  it("ters kayıt önerisi yalnız accounting.reversal:request yetkisiyle görünür", async () => {
    const withReq = [
      { screen: "accounting.journal", actions: ["view", "post"] },
      { screen: "accounting.reversal", actions: ["view", "request"] },
    ];
    const { unmount } = render(<JournalPage />, { wrapper: testWrapper(routes().fetch, withReq) });
    await waitFor(() => expect(screen.getByText("Sentetik fiş")).toBeTruthy());
    expect(screen.getByRole("button", { name: "Ters kayıt öner" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "Yevmiye kaydı gir" })).toBeTruthy();
    unmount();
    render(<JournalPage />, { wrapper: testWrapper(routes().fetch, [{ screen: "accounting.journal", actions: ["view"] }]) });
    await waitFor(() => expect(screen.getByText("Sentetik fiş")).toBeTruthy());
    expect(screen.queryByRole("button", { name: "Ters kayıt öner" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Yevmiye kaydı gir" })).toBeNull();
  });
});

describe("ReversalsPage", () => {
  it("bekleyen isteği onay yetkisiyle karara bağlanabilir gösterir", async () => {
    const body = {
      items: [{ id: ID, journalId: ID, entryDate: "2026-12-04", status: "Pending", requestedAt: "2026-12-04T08:00:00Z", requestedBy: ID, decidedBy: null, decidedAt: null, reversalJournalId: null }],
      nextCursor: null,
    };
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/accounting/reversals", body }]);
    render(<ReversalsPage />, { wrapper: testWrapper(fake.fetch, [{ screen: "accounting.reversal", actions: ["view", "approve"] }]) });
    await waitFor(() => expect(screen.getByRole("button", { name: "Kararı kaydet" })).toBeTruthy());
    expect(fake.requests[0]?.url.searchParams.get("status")).toBe("Pending");
  });
});

describe("yardımcılar", () => {
  const line = (side: string, amount: string, accountCode = "100") => ({ key: amount + side, accountCode, side, currency: "TRY", amount, memo: "" });

  it("yevmiye satırları dengeliyse kurulur, dengesiz/eksik hesapta null", () => {
    expect(toJournalLines([line("Debit", "10,5"), line("Credit", "10.50", "600")])).toHaveLength(2);
    expect(toJournalLines([line("Debit", "10"), line("Credit", "9", "600")])).toBeNull();
    expect(toJournalLines([line("Debit", "10"), line("Credit", "10", "")])).toBeNull();
    expect(toJournalLines([line("Debit", "10")])).toBeNull();
  });

  it("vergi oranı: boş = vergisiz, 100 üstü geçersiz", () => {
    expect(parseOptionalRate("")).toBeNull();
    expect(parseOptionalRate("10,5")).toBe("10.5");
    expect(parseOptionalRate("101")).toBeUndefined();
    expect(parseOptionalRate("x")).toBeUndefined();
  });

  it("rapor dönemi ayın ilk gününden bugüne; ters aralık geçersiz", () => {
    expect(defaultPeriod(new Date(2026, 11, 4))).toEqual({ from: "2026-12-01", to: "2026-12-04" });
    expect(validRange("2026-12-05", "2026-12-04")).toBe(false);
    expect(validRange("", "2026-12-04")).toBe(false);
  });
});
