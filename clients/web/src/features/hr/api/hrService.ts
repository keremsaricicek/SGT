import type { Schemas, SgtApi } from "@/shared/api/client";
import type { CursorPage } from "@/shared/hooks/useCursorList";

export const HR_PAGE_SIZE = 50;

type Page<T> = { items: T[]; nextCursor: string | null };

function cursorPage<T>(page: Page<T>): CursorPage<T> {
  return { items: page.items, nextCursor: page.nextCursor };
}

export type EmployeeListItem = Schemas["EmployeeListItem"];
export type EmployeeLookupItem = Schemas["EmployeeLookupItem"];
export type EmployeeView = Schemas["EmployeeView"];
export type LeaveView = Schemas["LeaveView"];
export type ShiftView = Schemas["ShiftView"];
export type AttendanceView = Schemas["AttendanceView"];
export type AdvanceView = Schemas["AdvanceView"];
export type DeductionView = Schemas["DeductionView"];
export type PayrollRunView = Schemas["PayrollRunView"];
export type PayrollLineView = Schemas["PayrollLineView"];
export type PerformanceView = Schemas["PerformanceView"];
export type DisciplineView = Schemas["DisciplineView"];
export type CandidateListItem = Schemas["CandidateListItem"];
export type BlacklistView = Schemas["BlacklistView"];
export type GamingBanView = Schemas["GamingBanView"];
export type ContractView = Schemas["ContractView"];
export type CredentialView = Schemas["CredentialView"];
export type EmployeeDocumentView = Schemas["EmployeeDocumentView"];
export type OvertimeView = Schemas["OvertimeView"];
export type TroncView = Schemas["TroncView"];
export type TroncShareView = Schemas["TroncShareView"];
export type CandidateView = Schemas["CandidateView"];
export type HireCandidateBody = Schemas["HireCandidateRequest"];

/** İK (Casino personeli) uçları: personel, özlük, izin, vardiya, avans/kesinti, bordro, performans, disiplin, aday, yasaklar. */
export interface HrService {
  employees(filter: { status?: string; q?: string }, cursor: string | null): Promise<CursorPage<EmployeeListItem>>;
  /** Seçim araması: yalnız aktif personel, ad ya da sicil başlangıcı; en çok `limit` kayıt. */
  lookupEmployees(term: string, limit: number): Promise<EmployeeLookupItem[]>;
  hire(body: Schemas["HireEmployeeRequest"]): Promise<void>;
  terminate(employeeId: string, date: string, reasonCode: string): Promise<void>;
  employee(employeeId: string): Promise<EmployeeView>;
  contracts(employeeId: string): Promise<ContractView[]>;
  credentials(employeeId: string): Promise<CredentialView[]>;
  documents(employeeId: string): Promise<EmployeeDocumentView[]>;
  uploadDocument(employeeId: string, body: Schemas["UploadEmployeeDocumentRequest"]): Promise<void>;
  leaves(status: string, employeeId: string, cursor: string | null): Promise<CursorPage<LeaveView>>;
  requestLeave(body: Schemas["RequestLeaveRequest"]): Promise<void>;
  decideLeave(requestId: string, approve: boolean, reasonCode: string): Promise<void>;
  shifts(from: string, to: string, employeeId: string, cursor: string | null): Promise<CursorPage<ShiftView>>;
  planShift(body: Schemas["PlanShiftRequest"]): Promise<void>;
  cancelShift(shiftId: string, reasonCode: string): Promise<void>;
  attendance(from: string, to: string, employeeId: string, cursor: string | null): Promise<CursorPage<AttendanceView>>;
  advances(status: string, cursor: string | null): Promise<CursorPage<AdvanceView>>;
  requestAdvance(body: Schemas["RequestAdvanceRequest"]): Promise<void>;
  decideAdvance(advanceId: string, approve: boolean, reasonCode: string): Promise<void>;
  deductions(status: string, cursor: string | null): Promise<CursorPage<DeductionView>>;
  requestDeduction(body: Schemas["RequestDeductionRequest"]): Promise<void>;
  decideDeduction(deductionId: string, approve: boolean, reasonCode: string): Promise<void>;
  payrollRuns(status: string, cursor: string | null): Promise<CursorPage<PayrollRunView>>;
  createPayrollRun(body: Schemas["CreatePayrollRunRequest"]): Promise<void>;
  decidePayrollRun(runId: string, approve: boolean, reasonCode: string): Promise<void>;
  payPayrollRun(runId: string, reasonCode: string): Promise<void>;
  payrollLines(runId: string, cursor: string | null): Promise<CursorPage<PayrollLineView>>;
  performance(employeeId: string, cursor: string | null): Promise<CursorPage<PerformanceView>>;
  recordPerformance(body: Schemas["RecordPerformanceRequest"]): Promise<void>;
  discipline(employeeId: string, cursor: string | null): Promise<CursorPage<DisciplineView>>;
  recordDiscipline(body: Schemas["RecordDisciplineRequest"]): Promise<void>;
  candidates(stage: string, cursor: string | null): Promise<CursorPage<CandidateListItem>>;
  candidate(candidateId: string): Promise<CandidateView>;
  addCandidate(body: Schemas["AddCandidateRequest"]): Promise<void>;
  moveCandidate(candidateId: string, stage: string, reasonCode: string): Promise<void>;
  hireCandidate(candidateId: string, body: HireCandidateBody): Promise<void>;
  overtime(status: string, employeeId: string, cursor: string | null): Promise<CursorPage<OvertimeView>>;
  requestOvertime(body: Schemas["RequestOvertimeRequest"]): Promise<void>;
  decideOvertime(requestId: string, approve: boolean, reasonCode: string): Promise<void>;
  tronc(status: string, cursor: string | null): Promise<CursorPage<TroncView>>;
  troncPool(poolId: string): Promise<TroncView>;
  createTronc(body: Schemas["CreateTroncRequest"]): Promise<void>;
  decideTronc(poolId: string, approve: boolean, reasonCode: string): Promise<void>;
  blacklist(active: boolean | undefined, cursor: string | null): Promise<CursorPage<BlacklistView>>;
  addBlacklist(body: Schemas["AddBlacklistRequest"]): Promise<void>;
  removeBlacklist(entryId: string, reasonCode: string): Promise<void>;
  gamingBans(active: boolean | undefined, cursor: string | null): Promise<CursorPage<GamingBanView>>;
  addGamingBan(employeeId: string, body: Schemas["AddGamingBanRequest"]): Promise<void>;
  removeGamingBan(banId: string, reasonCode: string): Promise<void>;
}

/**
 * Sorgu parametreleri: boş değerler istekten çıkarılır. Çıktı tipi openapi-fetch'in sorgu tipine
 * bağlanamadığı için çağrılarda `as never` kullanılır; ad ve tipler OpenAPI sözleşmesiyle aynıdır.
 */
function q(values: Record<string, string | number | boolean | undefined | null>): Record<string, string | number | boolean> {
  const out: Record<string, string | number | boolean> = {};
  for (const [key, value] of Object.entries(values)) if (value !== undefined && value !== null && value !== "") out[key] = value;
  return out;
}

export function createHrService(api: SgtApi): HrService {
  const { client } = api;
  return {
    async employees({ status, q: term }, cursor) {
      const r = await api.data<Page<EmployeeListItem>>(
        client.GET("/api/v1/hr/employees", { params: { query: q({ status, q: term, cursor, limit: HR_PAGE_SIZE }) as never } }),
      );
      return cursorPage(r);
    },
    async lookupEmployees(term, limit) {
      const r = await api.data<Page<EmployeeLookupItem>>(
        client.GET("/api/v1/hr/employees/lookup", { params: { query: q({ q: term.trim(), limit }) as never } }),
      );
      return r.items;
    },
    hire: (body) => api.done(client.POST("/api/v1/hr/employees", { body })),
    terminate: (employeeId, date, reasonCode) =>
      api.done(client.POST("/api/v1/hr/employees/{employeeId}/terminate", { params: { path: { employeeId } }, body: { date, reasonCode } })),
    employee: (employeeId) => api.data<EmployeeView>(client.GET("/api/v1/hr/employees/{employeeId}", { params: { path: { employeeId } } })),
    contracts: (employeeId) => api.data<ContractView[]>(client.GET("/api/v1/hr/employees/{employeeId}/contracts", { params: { path: { employeeId } } })),
    credentials: (employeeId) =>
      api.data<CredentialView[]>(client.GET("/api/v1/hr/employees/{employeeId}/credentials", { params: { path: { employeeId } } })),
    documents: (employeeId) =>
      api.data<EmployeeDocumentView[]>(client.GET("/api/v1/hr/employees/{employeeId}/documents", { params: { path: { employeeId } } })),
    uploadDocument: (employeeId, body) =>
      api.done(client.POST("/api/v1/hr/employees/{employeeId}/documents", { params: { path: { employeeId } }, body })),
    async leaves(status, employeeId, cursor) {
      const r = await api.data<Page<LeaveView>>(
        client.GET("/api/v1/hr/leaves", { params: { query: q({ status, employeeId, cursor, limit: HR_PAGE_SIZE }) as never } }),
      );
      return cursorPage(r);
    },
    requestLeave: (body) => api.done(client.POST("/api/v1/hr/leaves", { body })),
    decideLeave: (requestId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/hr/leaves/{requestId}/decision", { params: { path: { requestId } }, body: { approve, reasonCode } })),
    async shifts(from, to, employeeId, cursor) {
      const r = await api.data<Page<ShiftView>>(
        client.GET("/api/v1/hr/shifts", { params: { query: q({ from, to, employeeId, cursor, limit: HR_PAGE_SIZE }) as never } }),
      );
      return cursorPage(r);
    },
    planShift: (body) => api.done(client.POST("/api/v1/hr/shifts", { body })),
    cancelShift: (shiftId, reasonCode) =>
      api.done(client.POST("/api/v1/hr/shifts/{shiftId}/cancel", { params: { path: { shiftId } }, body: { reasonCode } })),
    async attendance(from, to, employeeId, cursor) {
      const r = await api.data<Page<AttendanceView>>(
        client.GET("/api/v1/hr/attendance", { params: { query: q({ from, to, employeeId, cursor, limit: HR_PAGE_SIZE }) as never } }),
      );
      return cursorPage(r);
    },
    async advances(status, cursor) {
      const r = await api.data<Page<AdvanceView>>(client.GET("/api/v1/hr/advances", { params: { query: q({ status, cursor, limit: HR_PAGE_SIZE }) as never } }));
      return cursorPage(r);
    },
    requestAdvance: (body) => api.done(client.POST("/api/v1/hr/advances", { body })),
    decideAdvance: (advanceId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/hr/advances/{advanceId}/decision", { params: { path: { advanceId } }, body: { approve, reasonCode } })),
    async deductions(status, cursor) {
      const r = await api.data<Page<DeductionView>>(client.GET("/api/v1/hr/deductions", { params: { query: q({ status, cursor, limit: HR_PAGE_SIZE }) as never } }));
      return cursorPage(r);
    },
    requestDeduction: (body) => api.done(client.POST("/api/v1/hr/deductions", { body })),
    decideDeduction: (deductionId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/hr/deductions/{deductionId}/decision", { params: { path: { deductionId } }, body: { approve, reasonCode } })),
    async payrollRuns(status, cursor) {
      const r = await api.data<Page<PayrollRunView>>(client.GET("/api/v1/hr/payroll/runs", { params: { query: q({ status, cursor, limit: HR_PAGE_SIZE }) as never } }));
      return cursorPage(r);
    },
    createPayrollRun: (body) => api.done(client.POST("/api/v1/hr/payroll/runs", { body })),
    decidePayrollRun: (runId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/hr/payroll/runs/{runId}/decision", { params: { path: { runId } }, body: { approve, reasonCode } })),
    payPayrollRun: (runId, reasonCode) => api.done(client.POST("/api/v1/hr/payroll/runs/{runId}/pay", { params: { path: { runId } }, body: { reasonCode } })),
    async payrollLines(runId, cursor) {
      const r = await api.data<Page<PayrollLineView>>(
        client.GET("/api/v1/hr/payroll/runs/{runId}/lines", { params: { path: { runId }, query: q({ cursor, limit: HR_PAGE_SIZE }) as never } }),
      );
      return cursorPage(r);
    },
    async performance(employeeId, cursor) {
      const r = await api.data<Page<PerformanceView>>(client.GET("/api/v1/hr/performance-reviews", { params: { query: q({ employeeId, cursor, limit: HR_PAGE_SIZE }) as never } }));
      return cursorPage(r);
    },
    recordPerformance: (body) => api.done(client.POST("/api/v1/hr/performance-reviews", { body })),
    async discipline(employeeId, cursor) {
      const r = await api.data<Page<DisciplineView>>(client.GET("/api/v1/hr/discipline-records", { params: { query: q({ employeeId, cursor, limit: HR_PAGE_SIZE }) as never } }));
      return cursorPage(r);
    },
    recordDiscipline: (body) => api.done(client.POST("/api/v1/hr/discipline-records", { body })),
    async candidates(stage, cursor) {
      const r = await api.data<Page<CandidateListItem>>(client.GET("/api/v1/hr/recruitment/candidates", { params: { query: q({ stage, cursor, limit: HR_PAGE_SIZE }) as never } }));
      return cursorPage(r);
    },
    candidate: (candidateId) =>
      api.data<CandidateView>(client.GET("/api/v1/hr/recruitment/candidates/{candidateId}", { params: { path: { candidateId } } })),
    addCandidate: (body) => api.done(client.POST("/api/v1/hr/recruitment/candidates", { body })),
    moveCandidate: (candidateId, stage, reasonCode) =>
      api.done(client.POST("/api/v1/hr/recruitment/candidates/{candidateId}/stage", { params: { path: { candidateId } }, body: { stage, reasonCode } })),
    hireCandidate: (candidateId, body) =>
      api.done(client.POST("/api/v1/hr/recruitment/candidates/{candidateId}/hire", { params: { path: { candidateId } }, body })),
    async overtime(status, employeeId, cursor) {
      const r = await api.data<Page<OvertimeView>>(
        client.GET("/api/v1/hr/overtime", { params: { query: q({ status, employeeId, cursor, limit: HR_PAGE_SIZE }) as never } }),
      );
      return cursorPage(r);
    },
    requestOvertime: (body) => api.done(client.POST("/api/v1/hr/overtime", { body })),
    decideOvertime: (requestId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/hr/overtime/{requestId}/decision", { params: { path: { requestId } }, body: { approve, reasonCode } })),
    async tronc(status, cursor) {
      const r = await api.data<Page<TroncView>>(client.GET("/api/v1/hr/tronc", { params: { query: q({ status, cursor, limit: HR_PAGE_SIZE }) as never } }));
      return cursorPage(r);
    },
    troncPool: (poolId) => api.data<TroncView>(client.GET("/api/v1/hr/tronc/{poolId}", { params: { path: { poolId } } })),
    createTronc: (body) => api.done(client.POST("/api/v1/hr/tronc", { body })),
    decideTronc: (poolId, approve, reasonCode) =>
      api.done(client.POST("/api/v1/hr/tronc/{poolId}/decision", { params: { path: { poolId } }, body: { approve, reasonCode } })),
    async blacklist(active, cursor) {
      const r = await api.data<Page<BlacklistView>>(client.GET("/api/v1/hr/blacklist", { params: { query: q({ active, cursor, limit: HR_PAGE_SIZE }) as never } }));
      return cursorPage(r);
    },
    addBlacklist: (body) => api.done(client.POST("/api/v1/hr/blacklist", { body })),
    removeBlacklist: (entryId, reasonCode) =>
      api.done(client.POST("/api/v1/hr/blacklist/{entryId}/remove", { params: { path: { entryId } }, body: { reasonCode } })),
    async gamingBans(active, cursor) {
      const r = await api.data<Page<GamingBanView>>(client.GET("/api/v1/hr/gaming-bans", { params: { query: q({ active, cursor, limit: HR_PAGE_SIZE }) as never } }));
      return cursorPage(r);
    },
    addGamingBan: (employeeId, body) =>
      api.done(client.POST("/api/v1/hr/employees/{employeeId}/gaming-ban", { params: { path: { employeeId } }, body })),
    removeGamingBan: (banId, reasonCode) =>
      api.done(client.POST("/api/v1/hr/gaming-bans/{banId}/remove", { params: { path: { banId } }, body: { reasonCode } })),
  };
}
