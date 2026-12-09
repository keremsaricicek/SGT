import type { SgtApi } from "@/shared/api/client";
import type { PlayerDocument, PlayerHistoryPage, RestrictionHistory, UploadDocumentInput } from "./types";

const PAGE_SIZE = 50;

/** Oyuncu geçmişi, belgeler ve kısıtlama geçmişi (Spec 020, 021, 024). Belge içeriği yalnızca gerekçe koduyla indirilir ve denetime düşer. */
export interface PlayerHistoryService {
  history(playerId: string, range: { from: string; to: string; cursor: string | null }): Promise<PlayerHistoryPage>;
  documents(playerId: string): Promise<PlayerDocument[]>;
  upload(playerId: string, input: UploadDocumentInput): Promise<void>;
  download(playerId: string, documentId: string, reasonCode: string): Promise<Blob>;
  archive(playerId: string, documentId: string, reasonCode: string): Promise<void>;
  restrictionHistory(playerId: string): Promise<RestrictionHistory[]>;
}

/** Dosyayı base64 metne çevirir (data URL önekini atar). */
export function fileToBase64(file: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onerror = () => reject(reader.error ?? new Error("Dosya okunamadı."));
    reader.onload = () => {
      const text = typeof reader.result === "string" ? reader.result : "";
      resolve(text.slice(text.indexOf(",") + 1));
    };
    reader.readAsDataURL(file);
  });
}

export function createPlayerHistoryService(api: SgtApi): PlayerHistoryService {
  const { client } = api;
  const path = (playerId: string) => ({ path: { playerId } });
  return {
    history: (playerId, { from, to, cursor }) =>
      api.data<PlayerHistoryPage>(
        client.GET("/api/v1/players/{playerId}/history", {
          params: { path: { playerId }, query: { from, to, ...(cursor ? { cursor } : {}), limit: PAGE_SIZE } },
        }),
      ),
    documents: (playerId) => api.data<PlayerDocument[]>(client.GET("/api/v1/players/{playerId}/documents", { params: path(playerId) })),
    upload: (playerId, body) => api.done(client.POST("/api/v1/players/{playerId}/documents", { params: path(playerId), body })),
    download: (playerId, documentId, reasonCode) =>
      api.data<Blob>(
        client.GET("/api/v1/players/{playerId}/documents/{documentId}/content", {
          params: { path: { playerId, documentId }, query: { reasonCode } },
          parseAs: "blob",
        }),
      ),
    archive: (playerId, documentId, reasonCode) =>
      api.done(
        client.POST("/api/v1/players/{playerId}/documents/{documentId}/archive", { params: { path: { playerId, documentId } }, body: { reasonCode } }),
      ),
    restrictionHistory: (playerId) =>
      api.data<RestrictionHistory[]>(client.GET("/api/v1/players/{playerId}/restrictions", { params: path(playerId) })),
  };
}
