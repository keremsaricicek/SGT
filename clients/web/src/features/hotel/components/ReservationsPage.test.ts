import { describe, expect, it } from "vitest";
import { nightCount } from "./ReservationsPage";
import { label } from "@/shared/i18n/dynamicLabel";

describe("otel ekran yardımcıları", () => {
  it("gece sayısı çıkış girişten sonra değilse null döner", () => {
    expect(nightCount("2026-12-05", "2026-12-08")).toBe(3);
    expect(nightCount("2026-12-08", "2026-12-08")).toBeNull();
    expect(nightCount("2026-12-08", "2026-12-05")).toBeNull();
    expect(nightCount("", "2026-12-05")).toBeNull();
  });

  it("bilinmeyen dinamik kod sözlükte yoksa kodun kendisini gösterir", () => {
    const t = (key: string) => `T:${key}`;
    expect(label(t as never, "hotel.folio.kind.Spa")).toBe("T:hotel.folio.kind.Spa");
    expect(label(t as never, "hotel.unknown.code")).toBe("hotel.unknown.code");
  });
});
