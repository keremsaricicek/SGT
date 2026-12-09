import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { EmployeePicker } from "./EmployeePicker";

const ID = "66666666-6666-4666-8666-666666666666";
const ITEMS = [{ id: ID, number: "E0007", firstName: "Deniz", lastName: "Örnek" }];

describe("EmployeePicker", () => {
  it("sicil ve adı gösterir, kimliği göstermez ve seçimde kimliği döndürür", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/hr/employees/lookup", body: { items: ITEMS, nextCursor: null } }]);
    const onChange = vi.fn();
    render(<EmployeePicker value="" onChange={onChange} required />, { wrapper: testWrapper(fake.fetch, []) });
    await waitFor(() => expect(screen.getByRole("option", { name: "E0007 · Deniz Örnek" })).toBeTruthy());
    expect(screen.queryByText(ID)).toBeNull();
    fireEvent.change(screen.getByRole("combobox"), { target: { value: ID } });
    expect(onChange).toHaveBeenCalledWith(ID);
  });

  it("yazılan metni arama olarak gönderir", async () => {
    const fake = fakeFetch([{ method: "GET", path: "/api/v1/hr/employees/lookup", body: { items: ITEMS, nextCursor: null } }]);
    render(<EmployeePicker value="" onChange={() => {}} />, { wrapper: testWrapper(fake.fetch, []) });
    fireEvent.change(screen.getByRole("textbox"), { target: { value: "Den" } });
    await waitFor(() => expect(fake.requests.some((r) => r.url.searchParams.get("q") === "Den")).toBe(true));
  });
});
