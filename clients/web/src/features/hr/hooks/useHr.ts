"use client";

import { useApiQuery } from "@/shared/hooks/useApiQuery";
import { useCursorList } from "@/shared/hooks/useCursorList";
import { createHrService } from "../api/hrService";
import type { AttendanceView, BlacklistView, GamingBanView, LeaveView, ShiftView } from "../api/hrService";

/** Liste anahtarı: filtre ve yenileme belirteci değişince ilk sayfa yeniden yüklenir. */
export function useEmployeeList(status: string, term: string, token: number) {
  return useCursorList(`hr/employees?${status}&${term}#${token}`, (api, cursor) =>
    createHrService(api).employees({ status: status || undefined, q: term || undefined }, cursor),
  );
}

export function useEmployee(employeeId: string) {
  return useApiQuery(`hr/employees/${employeeId}`, (api) => createHrService(api).employee(employeeId));
}

export function useEmployeeFile(employeeId: string, token: number) {
  return useApiQuery(`hr/employees/${employeeId}/files#${token}`, async (api) => {
    const svc = createHrService(api);
    const [contracts, credentials, documents] = await Promise.all([svc.contracts(employeeId), svc.credentials(employeeId), svc.documents(employeeId)]);
    return { contracts, credentials, documents };
  });
}

export function useLeaves(status: string, token: number) {
  return useCursorList<LeaveView>(`hr/leaves?${status}#${token}`, (api, cursor) => createHrService(api).leaves(status, "", cursor));
}

export function useShifts(from: string, to: string, employeeId: string, token: number) {
  return useCursorList<ShiftView>(`hr/shifts?${from}&${to}&${employeeId}#${token}`, (api, cursor) => createHrService(api).shifts(from, to, employeeId, cursor));
}

export function useAttendance(from: string, to: string, employeeId: string, token: number) {
  return useCursorList<AttendanceView>(`hr/attendance?${from}&${to}&${employeeId}#${token}`, (api, cursor) =>
    createHrService(api).attendance(from, to, employeeId, cursor),
  );
}

export function useBlacklist(token: number) {
  return useCursorList<BlacklistView>(`hr/blacklist#${token}`, (api, cursor) => createHrService(api).blacklist(true, cursor));
}

export function useGamingBans(token: number) {
  return useCursorList<GamingBanView>(`hr/gaming-bans#${token}`, (api, cursor) => createHrService(api).gamingBans(true, cursor));
}
