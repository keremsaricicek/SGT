import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createAccountingService, journalBalance } from "./accountingService";

const ID = "22222222-2222-4222-8222-222222222222";

describe("journalBalance", () => {
  it("borç ve alacak toplamını kuruş doğruluğunda karşılaştırır (float yok)", () => {
    const lines = [
      { accountCode: "100", currency: "TRY", side: "Debit", amount: "0.10" },
      { accountCode: "100", currency: "TRY", side: "Debit", amount: "0.20" },
      { accountCode: "600", currency: "TRY", side: "Credit", amount: "0,30" },
    ];
    expect(journalBalance(lines)).toEqual([{ currency: "TRY", debit: "0.30", credit: "0.30", balanced: true }]);
  });

  it("para birimi bazında dengesizliği bildirir; geçersiz tutarda null", () => {
    expect(journalBalance([
      { accountCode: "100", currency: "EUR", side: "Debit", amount: "10" },
      { accountCode: "600", currency: "EUR", side: "Credit", amount: "9.99" },
    ])?.[0]?.balanced).toBe(false);
    expect(journalBalance([{ accountCode: "100", currency: "TRY", side: "Debit", amount: "abc" }])).toBeNull();
  });
});

describe("AccountingService", () => {
  it("hesap planını imleç ve aktiflik filtresiyle listeler, tohum çalıştırır", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/accounting/accounts", body: { items: [], nextCursor: null } },
      { method: "POST", path: "/api/v1/accounting/accounts/seed-standard", body: { added: 3, alreadyPresent: 0 } },
      { method: "POST", path: "/api/v1/accounting/accounts/100/deactivate" },
    ]);
    const svc = createAccountingService(testApi(fake.fetch));
    await svc.accounts({ activeOnly: true, cursor: "c1" });
    await expect(svc.seedStandard("SETUP")).resolves.toEqual({ added: 3, alreadyPresent: 0 });
    await svc.deactivateAccount("100", "CLOSED");
    expect(fake.requests[0]?.url.searchParams.get("activeOnly")).toBe("true");
    expect(fake.requests[0]?.url.searchParams.get("cursor")).toBe("c1");
  });

  it("yevmiye listesini tarih ve hesapla süzer, kaydı gönderir", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/accounting/journals", body: { items: [], nextCursor: null } },
      { method: "POST", path: "/api/v1/accounting/journals", status: 201, body: { id: ID } },
    ]);
    const svc = createAccountingService(testApi(fake.fetch));
    await svc.journals({ from: "2026-12-01", to: "2026-12-31", accountCode: "100" });
    await svc.postJournal({ journalId: ID, entryDate: "2026-12-04", description: "Düzeltme", lines: [], reasonCode: "ADJ" });
    const q = fake.requests[0]?.url.searchParams;
    expect(q?.get("from")).toBe("2026-12-01");
    expect(q?.get("accountCode")).toBe("100");
    expect(fake.requests[1]?.body).toMatchObject({ journalId: ID, description: "Düzeltme" });
  });

  it("ters kaydı önerir ve karara bağlar", async () => {
    const fake = fakeFetch([
      { method: "POST", path: `/api/v1/accounting/journals/${ID}/reversal-requests`, status: 201, body: { id: ID } },
      { method: "POST", path: `/api/v1/accounting/reversals/${ID}/decision` },
    ]);
    const svc = createAccountingService(testApi(fake.fetch));
    await svc.requestReversal(ID, { requestId: ID, entryDate: "2026-12-04", reasonCode: "WRONG" });
    await svc.decideReversal(ID, true, "OK");
    expect(fake.requests[1]?.body).toEqual({ approve: true, reasonCode: "OK" });
  });

  it("eşleme önerir/onaylar, askıdakileri yeniden işler, dönemi kapatır", async () => {
    const fake = fakeFetch([
      { method: "POST", path: "/api/v1/accounting/mappings/proposals", status: 201, body: { id: ID } },
      { method: "POST", path: `/api/v1/accounting/mappings/proposals/${ID}/decision` },
      { method: "POST", path: "/api/v1/accounting/suspense/reprocess", body: { attempted: 2, resolved: 1, stillOpen: 1, nextCursor: null } },
      { method: "POST", path: "/api/v1/accounting/periods/2026/11/close", status: 201, body: { id: ID } },
    ]);
    const svc = createAccountingService(testApi(fake.fetch));
    await svc.proposeMapping({ requestId: ID, sourceKey: "fb.sale", debitAccount: "100", creditAccount: "600", taxRatePercent: null, taxAccount: null, reasonCode: "MAP" });
    await svc.decideMapping(ID, true, "OK");
    await expect(svc.reprocess(null, null, "FIXED")).resolves.toMatchObject({ resolved: 1 });
    await svc.closePeriod(2026, 11, ID, "MONTH_END");
    expect(fake.requests[2]?.body).toEqual({ entryDate: null, reasonCode: "FIXED", cursor: null });
    expect(fake.requests[3]?.body).toEqual({ requestId: ID, reasonCode: "MONTH_END" });
  });

  it("raporları dönem parametreleriyle okur", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/accounting/reports/trial-balance", body: {} },
      { method: "GET", path: "/api/v1/accounting/reports/balance-sheet", body: {} },
      { method: "GET", path: "/api/v1/accounting/reports/income-statement", body: {} },
    ]);
    const svc = createAccountingService(testApi(fake.fetch));
    await svc.trialBalance("2026-12-01", "2026-12-31");
    await svc.balanceSheet("2026-12-31");
    await svc.incomeStatement("2026-12-01", "2026-12-31");
    expect(fake.requests[1]?.url.searchParams.get("asOf")).toBe("2026-12-31");
    expect(fake.requests[2]?.url.searchParams.get("to")).toBe("2026-12-31");
  });
});
