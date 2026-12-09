import type { Schemas, SgtApi } from "@/shared/api/client";

/** Yazdırma (Spec 070): vardiya fişi (GET, cage.shift:print) ve makbuz (POST, cage.receipt:print) PDF'leri. Yanıt ikilidir (Blob). */
export type PrintLang = "tr" | "en";
export type ReceiptBody = Schemas["ReceiptRequest"];

export function createPrintService(api: SgtApi) {
  const { client } = api;
  return {
    shiftSlip: (shiftId: string, lang: PrintLang) =>
      api.data<Blob>(
        client.GET("/api/v1/cage/shifts/{shiftId}/slip.pdf", { params: { path: { shiftId }, query: { lang } }, parseAs: "blob" }),
      ),
    receipt: (body: ReceiptBody, lang: PrintLang) =>
      api.data<Blob>(client.POST("/api/v1/cage/receipts.pdf", { params: { query: { lang } }, body, parseAs: "blob" })),
  };
}

/** PDF'i yerel dosya olarak indirir; dosya adı yalnızca güvenli karakterlerden oluşur. */
export function downloadPdf(blob: Blob, name: string): void {
  const safe = name.replace(/[^A-Za-z0-9_-]+/g, "_").slice(0, 60) || "belge";
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = `${safe}.pdf`;
  link.click();
  URL.revokeObjectURL(url);
}
