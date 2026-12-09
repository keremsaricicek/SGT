import { render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { IncidentDetail } from "./IncidentDetail";

const ME = "11111111-1111-4111-8111-111111111111";
const OTHER = "22222222-2222-4222-8222-222222222222";
const INCIDENT = "33333333-3333-4333-8333-333333333333";

let currentUser: string | null = ME;
vi.mock("@/shared/auth/useCurrentUserId", () => ({ useCurrentUserId: () => currentUser }));

function report(closeRequestedBy: string) {
  return {
    id: INCIDENT,
    title: "Sentetik olay",
    category: "Dispute",
    severity: "Medium",
    location: "Masa 3",
    cameraRef: null,
    playerNumber: null,
    description: "Sentetik açıklama",
    occurredAt: "2026-12-04T10:00:00Z",
    status: "ClosePending",
    openedAt: "2026-12-04T10:05:00Z",
    openedBy: ME,
    resolution: "Sentetik çözüm",
    closeRequestedBy,
    closedBy: null,
    closedAt: null,
    notes: [],
    timeline: [],
  };
}

const MENU = [{ screen: "surveillance.incidents", actions: ["view", "note", "close", "approve_close", "open"] }];

function renderWith(closeRequestedBy: string) {
  const fake = fakeFetch([{ method: "GET", path: `/api/v1/audit/incidents/${INCIDENT}/report`, body: report(closeRequestedBy) }]);
  render(<IncidentDetail id={INCIDENT} version={0} onChanged={() => {}} />, { wrapper: testWrapper(fake.fetch, MENU) });
  return waitFor(() => expect(screen.getByText("Sentetik açıklama")).toBeTruthy());
}

describe("IncidentDetail", () => {
  it("kapatma talebini isteyen kişiye karar düğmesi gösterilmez", async () => {
    currentUser = ME;
    await renderWith(ME);
    expect(screen.queryByRole("button", { name: "Kapatma kararı" })).toBeNull();
    expect(screen.getByText("Kapatma talebi sizin; kararı başka bir yetkili verir.")).toBeTruthy();
  });

  it("başka bir yetkili için karar düğmesi çıkar ve kimlik (UUID) metni gösterilmez", async () => {
    currentUser = OTHER;
    await renderWith(ME);
    expect(screen.getByRole("button", { name: "Kapatma kararı" })).toBeTruthy();
    expect(screen.queryByText(ME)).toBeNull();
    expect(screen.queryByText(INCIDENT)).toBeNull();
  });
});
