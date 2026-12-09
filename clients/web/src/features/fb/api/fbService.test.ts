import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createFbService, decodeTabCursor, encodeTabCursor } from "./fbService";

const ID = "22222222-2222-4222-8222-222222222222";
const ID2 = "33333333-3333-4333-8333-333333333333";

describe("FbService", () => {
  it("adisyon sayfa imlecini beforeAt/beforeId çiftine çevirir ve geri çözer", async () => {
    const cursor = encodeTabCursor("2026-12-03T10:00:00Z", ID);
    expect(decodeTabCursor(cursor)).toEqual({ beforeAt: "2026-12-03T10:00:00Z", beforeId: ID });
    expect(decodeTabCursor("bozuk")).toBeNull();

    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/fb/tabs", body: { items: [], nextBeforeAt: "2026-12-03T09:00:00Z", nextBeforeId: ID2 } },
    ]);
    const page = await createFbService(testApi(fake.fetch)).tabs({ outletId: ID, status: "Open", cursor });
    const q = fake.requests[0]?.url.searchParams;
    expect(q?.get("outletId")).toBe(ID);
    expect(q?.get("status")).toBe("Open");
    expect(q?.get("beforeAt")).toBe("2026-12-03T10:00:00Z");
    expect(q?.get("beforeId")).toBe(ID);
    expect(page.nextCursor).toBe(encodeTabCursor("2026-12-03T09:00:00Z", ID2));
  });

  it("son sayfada imleç null olur", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/fb/tabs", body: { items: [], nextBeforeAt: null, nextBeforeId: null } }]);
    await expect(createFbService(testApi(fake.fetch)).tabs({})).resolves.toMatchObject({ nextCursor: null });
  });

  it("kalem ekler, iptal ister ve dört göz kararını gönderir", async () => {
    const fake = fakeFetch([
      { method: "POST", path: `/api/v1/fb/tabs/${ID}/lines`, status: 201, body: { id: ID2 } },
      { method: "POST", path: `/api/v1/fb/tabs/${ID}/voids`, status: 201, body: { id: ID2 } },
      { method: "POST", path: `/api/v1/fb/tabs/${ID}/voids/${ID2}/decision` },
    ]);
    const svc = createFbService(testApi(fake.fetch));
    await svc.addLine(ID, { lineId: ID2, menuItemId: ID, quantity: 2, reasonCode: "ORDER" });
    await svc.requestVoid(ID, { requestId: ID2, lineId: ID, note: "Yanlış sipariş", reasonCode: "CORRECTION" });
    await svc.decideVoid(ID, ID2, false, "MANAGER_REQUEST");
    expect(fake.requests[0]?.body).toMatchObject({ quantity: 2, reasonCode: "ORDER" });
    expect(fake.requests[1]?.body).toMatchObject({ lineId: ID, note: "Yanlış sipariş" });
    expect(fake.requests[2]?.body).toEqual({ approve: false, reasonCode: "MANAGER_REQUEST" });
  });

  it("adisyonu ödemelerle kapatır ve yeri atar", async () => {
    const fake = fakeFetch([
      { method: "POST", path: `/api/v1/fb/tabs/${ID}/close` },
      { method: "POST", path: `/api/v1/fb/tabs/${ID}/place` },
    ]);
    const svc = createFbService(testApi(fake.fetch));
    await svc.closeTab(ID, [{ paymentId: ID2, method: "Comp", amount: 120, playerId: ID, roomReference: null }], "PAID");
    await svc.assignPlace(ID, "Masa 7", "MOVED");
    expect(fake.requests[0]?.body).toEqual({ payments: [{ paymentId: ID2, method: "Comp", amount: 120, playerId: ID, roomReference: null }], reasonCode: "PAID" });
    expect(fake.requests[1]?.body).toEqual({ place: "Masa 7", reasonCode: "MOVED" });
  });

  it("reçete yoksa (204) null döner, kaydeder", async () => {
    const fake = fakeFetch([
      { method: "GET", path: `/api/v1/fb/recipes/${ID}` },
      { method: "PUT", path: `/api/v1/fb/recipes/${ID}` },
    ]);
    const svc = createFbService(testApi(fake.fetch));
    await expect(svc.recipe(ID)).resolves.toBeNull();
    await svc.saveRecipe(ID, [{ stockItemId: ID2, quantity: 0.25 }], "RECIPE");
    expect(fake.requests[1]?.body).toEqual({ lines: [{ stockItemId: ID2, quantity: 0.25 }], reasonCode: "RECIPE" });
  });

  it("menü ürününü tanımlar, fiyat değiştirir ve pasifleştirir", async () => {
    const fake = fakeFetch([
      { method: "GET", path: "/api/v1/fb/menu", body: [] },
      { method: "POST", path: "/api/v1/fb/menu", status: 201, body: { id: ID } },
      { method: "POST", path: `/api/v1/fb/menu/${ID}/price` },
      { method: "POST", path: `/api/v1/fb/menu/${ID}/active` },
    ]);
    const svc = createFbService(testApi(fake.fetch));
    await svc.menu(true);
    await svc.defineMenuItem({ itemId: ID, name: "Kahve", category: "İçecek", currency: "TRY", price: "85", taxRatePercent: "10", reasonCode: "NEW" });
    await svc.changePrice(ID, { currency: "TRY", price: "90", taxRatePercent: "10", reasonCode: "PRICE" });
    await svc.setActive(ID, false, "RETIRED");
    expect(fake.requests[0]?.url.searchParams.get("activeOnly")).toBe("true");
    expect(fake.requests[3]?.body).toEqual({ active: false, reasonCode: "RETIRED" });
  });

  it("stok hareketlerini imleçle okur, giriş/sayım/fire gönderir", async () => {
    const fake = fakeFetch([
      { method: "GET", path: `/api/v1/fb/stock/items/${ID}/movements`, body: { items: [], nextBeforeAt: null, nextBeforeId: null } },
      { method: "POST", path: "/api/v1/fb/stock/receipts", status: 201, body: { id: ID } },
      { method: "POST", path: "/api/v1/fb/stock/counts", status: 201, body: { id: ID } },
      { method: "POST", path: "/api/v1/fb/stock/waste", status: 201, body: { id: ID } },
    ]);
    const svc = createFbService(testApi(fake.fetch));
    await svc.movements(ID, encodeTabCursor("2026-12-03T10:00:00Z", ID2));
    await svc.receive({ movementId: ID, stockItemId: ID, quantity: "5", note: null, reasonCode: "DELIVERY" });
    await svc.count({ movementId: ID, stockItemId: ID, counted: "4", reasonCode: "COUNT" });
    await svc.waste({ movementId: ID, stockItemId: ID, quantity: "1", note: "Kırıldı", reasonCode: "WASTE" });
    expect(fake.requests[0]?.url.searchParams.get("beforeId")).toBe(ID2);
    expect(fake.requests).toHaveLength(4);
  });
});
