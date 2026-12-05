import type { Schemas, SgtApi } from "@/shared/api/client";

export type Terminal = Schemas["TerminalView"];
export type TerminalRegistration = Schemas["TerminalRegistration"];
export const TERMINAL_KINDS = ["Tablet", "TablePc"] as const;

/** Casino cihazları (Spec 027). Cihaz sırrı (deviceKey) kayıt ve anahtar yenilemede yalnızca bir kez döner; saklanmaz. */
export interface DevicesService {
  list(): Promise<Terminal[]>;
  register(code: string, kind: string, reasonCode: string): Promise<TerminalRegistration>;
  rotateKey(terminalId: string, reasonCode: string): Promise<TerminalRegistration>;
  revoke(terminalId: string, reasonCode: string): Promise<void>;
}

export function createDevicesService(api: SgtApi): DevicesService {
  const { client } = api;
  const params = (terminalId: string) => ({ params: { path: { terminalId } } });
  return {
    list: () => api.data<Terminal[]>(client.GET("/api/v1/floor/terminals")),
    register: (code, kind, reasonCode) =>
      api.data<TerminalRegistration>(client.POST("/api/v1/floor/terminals", { body: { code, kind: kind as "Tablet", reasonCode } })),
    rotateKey: (terminalId, reasonCode) =>
      api.data<TerminalRegistration>(client.POST("/api/v1/floor/terminals/{terminalId}/rotate-key", { ...params(terminalId), body: { reasonCode } })),
    revoke: (terminalId, reasonCode) =>
      api.done(client.POST("/api/v1/floor/terminals/{terminalId}/revoke", { ...params(terminalId), body: { reasonCode } })),
  };
}
