import { describe, expect, it } from "vitest";
import { readAsBase64 } from "./components/EmployeeDetailPage";

describe("personel belgesi yükleme", () => {
  it("dosyayı base64 gövdesine çevirir", async () => {
    const file = new File(["%PDF-1.4"], "kimlik.pdf", { type: "application/pdf" });
    const encoded = await readAsBase64(file);
    expect(atob(encoded)).toBe("%PDF-1.4");
  });
});
