import { act, renderHook, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { fakeFetch, testWrapper } from "@/test/fakeApi";
import { useCursorList } from "./useCursorList";

const PATH = "/api/v1/vault/operations";

describe("useCursorList", () => {
  it("ilk sayfayı yükler, devamını ekler ve imleç bitince durur", async () => {
    let call = 0;
    const base = fakeFetch([]);
    const fetch = async (request: Request) => {
      const url = new URL(request.url);
      base.requests.push({ method: request.method, url, headers: request.headers, body: undefined });
      call += 1;
      const page = url.searchParams.get("cursor") ? { items: [{ id: "b" }], nextCursor: null } : { items: [{ id: "a" }], nextCursor: "c1" };
      return new Response(JSON.stringify(page), { status: 200, headers: { "Content-Type": "application/json" } });
    };
    const { result } = renderHook(
      () =>
        useCursorList<{ id: string }>("ops", (api, cursor) =>
          api.data(api.client.GET(PATH, { params: { query: cursor ? { cursor } : {} } })),
        ),
      { wrapper: testWrapper(fetch) },
    );
    await waitFor(() => expect(result.current.items).toEqual([{ id: "a" }]));
    expect(result.current.hasMore).toBe(true);

    await act(async () => {
      await result.current.loadMore();
    });
    expect(result.current.items).toEqual([{ id: "a" }, { id: "b" }]);
    expect(result.current.hasMore).toBe(false);
    expect(call).toBe(2);
    expect(base.requests[1]?.url.searchParams.get("cursor")).toBe("c1");
  });
});
