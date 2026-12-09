import type { Schemas, SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";

export type PayrollRatesView = Schemas["RatesView"];
export type PayrollRatesData = Schemas["RatesData"];
export type CancellationView = Schemas["CancellationView"];
export type BackgroundCheckView = Schemas["BackgroundCheckView"];
export type AttendanceResult = Schemas["AttendanceResult"];

export interface RatesDraft {
  readonly requestId: string;
  readonly overtimeMultiplier: string;
  readonly incomeTaxPercent: string;
  readonly employeeSocialPercent: string;
  readonly employerSocialPercent: string;
  readonly monthlyHoursDivisor: string;
  readonly troncTaxable: boolean;
  readonly maxAdvancePercent: string;
}

export const HR_GAP_PAGE_SIZE = 50;
export const CANCELLATION_KINDS = ["Advance", "Deduction"] as const;
export const BACKGROUND_KINDS = ["Criminal", "Reference", "Credit", "Licensing"] as const;
export const BACKGROUND_RESULTS = ["Pending", "Passed", "Failed"] as const;

/**
 * İK boşlukları: bordro oranı, bordro iptali, sicil, puantaj, personel kartı ve oyuncu bağlama.
 * Sunucu uçları Sgt.Modules.HumanResources.Api (PayrollEndpoints, CasinoEndpoints, WorkforceEndpoints).
 */
export function createHrGapService(api: SgtApi) {
  const { client } = api;
  const page = <T>(p: { items: T[]; nextCursor: string | null | undefined }): CursorPage<T> => ({ items: p.items, nextCursor: p.nextCursor ?? null });
  return {
    payrollRates: (status: string, cursor: string | null) =>
      api.data<Schemas["PageOfRatesView"]>(client.GET("/api/v1/hr/payroll/rates", { params: { query: { ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: HR_GAP_PAGE_SIZE } } })).then(page),
    activeRates: () => api.data<PayrollRatesView | null>(client.GET("/api/v1/hr/payroll/rates/active", {})),
    proposeRates: (d: RatesDraft, reasonCode: string) =>
      api.done(
        client.POST("/api/v1/hr/payroll/rates", {
          body: {
            requestId: d.requestId,
            overtimeMultiplier: d.overtimeMultiplier,
            incomeTaxPercent: d.incomeTaxPercent,
            employeeSocialPercent: d.employeeSocialPercent,
            employerSocialPercent: d.employerSocialPercent,
            monthlyHoursDivisor: d.monthlyHoursDivisor,
            troncTaxable: d.troncTaxable,
            maxAdvancePercent: d.maxAdvancePercent,
            reasonCode,
          },
        }),
      ),
    decideRates: (ratesId: string, approve: boolean, reasonCode: string) =>
      api.done(client.POST("/api/v1/hr/payroll/rates/{ratesId}/decision", { params: { path: { ratesId } }, body: { approve, reasonCode } })),

    cancellations: (status: string, cursor: string | null) =>
      api.data<Schemas["PageOfCancellationView"]>(client.GET("/api/v1/hr/payroll/cancellations", { params: { query: { ...(status ? { status } : {}), ...(cursor ? { cursor } : {}), limit: HR_GAP_PAGE_SIZE } } })).then(page),
    requestCancellation: (requestId: string, kind: string, itemId: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/hr/payroll/cancellations", { body: { requestId, kind, itemId, reasonCode } })),
    decideCancellation: (cancellationId: string, approve: boolean, reasonCode: string) =>
      api.done(client.POST("/api/v1/hr/payroll/cancellations/{cancellationId}/decision", { params: { path: { cancellationId } }, body: { approve, reasonCode } })),

    backgroundChecks: (employeeId: string, cursor: string | null) =>
      api.data<Schemas["PageOfBackgroundCheckView"]>(
        client.GET("/api/v1/hr/background-checks", { params: { query: { ...(employeeId ? { employeeId } : {}), ...(cursor ? { cursor } : {}), limit: HR_GAP_PAGE_SIZE } } }),
      ).then(page),
    recordBackgroundCheck: (body: Schemas["RecordBackgroundCheckRequest"]) => api.done(client.POST("/api/v1/hr/background-checks", { body })),

    clockByCard: (requestId: string, cardNumber: string, direction: string | null, reasonCode: string) =>
      api.data<AttendanceResult>(client.POST("/api/v1/hr/attendance/clock", { body: { requestId, cardNumber, direction, reasonCode } })),
    correctAttendance: (requestId: string, employeeId: string, direction: string, at: string, reasonCode: string) =>
      api.data<AttendanceResult>(client.POST("/api/v1/hr/attendance/corrections", { body: { requestId, employeeId, direction, at, reasonCode } })),

    assignCard: (employeeId: string, cardNumber: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/hr/employees/{employeeId}/card", { params: { path: { employeeId } }, body: { cardNumber, reasonCode } })),
    cancelCard: (employeeId: string, reasonCode: string) =>
      api.done(client.POST("/api/v1/hr/employees/{employeeId}/card/cancel", { params: { path: { employeeId } }, body: { reasonCode } })),
    linkPlayer: (employeeId: string, playerId: string | null, reasonCode: string) =>
      api.done(client.POST("/api/v1/hr/employees/{employeeId}/link-player", { params: { path: { employeeId } }, body: { playerId, reasonCode } })),
  };
}
