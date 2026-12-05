import { describe, expect, it } from "vitest";
import { NAV_ENTRIES } from "./routes";
import { availableProducts, entriesOfProduct, landingPath, productOfPath } from "./products";

const only = (...screens: string[]) => NAV_ENTRIES.filter((e) => screens.includes(e.screen));

describe("ürünler", () => {
  it("yalnızca yetkili olunan ürünleri açar (lisans bilgisi yoksa izin kataloğundan)", () => {
    expect(availableProducts(only("player.search"))).toEqual(["splus"]);
    expect(availableProducts(only("hotel.reservations"))).toEqual(["svista"]);
    expect(availableProducts(only("player.search", "hotel.guests"))).toEqual(["splus", "svista"]);
    expect(availableProducts([])).toEqual([]);
  });

  it("lisans bilgisi geldiyse lisanssız ürünü menüde olsa da kapatır; S Slot lisansı S Plus içinde sayılır", () => {
    const both = only("player.search", "hotel.guests");
    expect(availableProducts(both, ["Core", "SPlus"])).toEqual(["splus"]);
    expect(availableProducts(both, ["Core", "SVista"])).toEqual(["svista"]);
    expect(availableProducts(both, ["Core", "SSlot"])).toEqual(["splus"]);
    expect(availableProducts(both, null)).toEqual(["splus", "svista"]);
    expect(availableProducts(both, ["Core"])).toEqual([]);
  });

  it("yolu ürüne eşler; bilinmeyen yol null", () => {
    expect(productOfPath("/otel/rezervasyonlar/abc")).toBe("svista");
    expect(productOfPath("/oyuncular/123")).toBe("splus");
    expect(productOfPath("/hesap/123")).toBe("splus");
    expect(productOfPath("/")).toBeNull();
  });

  it("slot grubu S Plus içindedir", () => {
    expect(entriesOfProduct(only("player.search", "hotel.guests"), "splus").map((e) => e.screen)).toEqual(["player.search"]);
  });

  it("son ekranı hatırlar, geçersizse ürünün ilk ekranına düşer", () => {
    const entries = only("player.search", "hotel.reservations", "hotel.guests");
    expect(landingPath("svista", entries, "/otel/misafirler")).toBe("/otel/misafirler");
    expect(landingPath("svista", entries, "/oyuncular")).toBe("/otel/rezervasyonlar");
    expect(landingPath("svista", entries, null)).toBe("/otel/rezervasyonlar");
    expect(landingPath("splus", entries, "/otel/misafirler")).toBe("/oyuncular");
  });
});
