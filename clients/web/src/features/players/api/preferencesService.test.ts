import { describe, expect, it } from "vitest";
import { fakeFetch, testApi } from "@/test/fakeApi";
import { createPreferencesService, emptyToNull } from "./preferencesService";

const P = "66666666-6666-4666-8666-666666666666";

describe("PreferencesService", () => {
  it("boş metni null yapar", () => {
    expect(emptyToNull("  ")).toBeNull();
    expect(emptyToNull(" viski ")).toBe("viski");
  });

  it("tercihleri okur ve gerekçeyle günceller", async () => {
    const fake = fakeFetch([
      { method: "GET", path: `/api/v1/players/${P}/preferences`, body: { smoking: "NoPreference" } },
      { method: "PUT", path: `/api/v1/players/${P}/preferences` },
    ]);
    const svc = createPreferencesService(testApi(fake.fetch));
    await svc.get(P);
    await svc.update(P, { drink: null, table: null, dealer: null, smoking: "NonSmoker", notes: null, reasonCode: "PREF" });
    expect(fake.requests[1]?.body).toMatchObject({ smoking: "NonSmoker", reasonCode: "PREF" });
  });
});
