import { act, renderHook, waitFor } from "@testing-library/react";
import { AuthProvider, useAuth } from "./AuthContext";
import { jsonResponse } from "./testUtils";

const user = { id: 7, displayName: "Ona" };
beforeEach(() => {
  global.fetch = jest.fn(() => jsonResponse(user));
});

async function restoreSession() {
  const { result } = renderHook(useAuth, { wrapper: AuthProvider });
  expect(result.current.isLoading).toBe(true);
  await waitFor(() => expect(result.current.isLoading).toBe(false));
  return result;
}

it.each([401, 500])(
  "finishes loading without signing in on %i",
  async (status) => {
    global.fetch.mockImplementationOnce(() => jsonResponse({}, status));
    const result = await restoreSession();
    expect(result.current.user).toBeNull();
  }
);
it("finishes loading when the session request fails", async () => {
  global.fetch.mockRejectedValueOnce(new Error("offline"));
  const result = await restoreSession();
  expect(result.current.user).toBeNull();
});

it("aborts session restoration on unmount", async () => {
  global.fetch.mockImplementationOnce(
    (url, { signal }) =>
      new Promise((resolve, reject) => {
        signal.addEventListener("abort", () => reject(new Error("aborted")));
      })
  );
  const { unmount } = renderHook(useAuth, { wrapper: AuthProvider });
  const [url, { signal }] = global.fetch.mock.calls[0];
  expect(url).toBe("/api/users/me");
  unmount();
  expect(signal.aborted).toBe(true);
});

it("restores the user and clears the session after logout", async () => {
  const result = await restoreSession();
  expect(result.current.user).toEqual(user);
  global.fetch.mockImplementationOnce(() => jsonResponse(null, 204));
  await act(async () => {
    await result.current.logout();
  });
  expect(global.fetch).toHaveBeenLastCalledWith("/api/users/logout", {
    method: "POST",
  });
  expect(result.current.user).toBeNull();
});

it("keeps the user signed in when logout fails", async () => {
  const result = await restoreSession();
  global.fetch.mockImplementationOnce(() => jsonResponse({}, 500));
  await expect(result.current.logout()).rejects.toThrow("Unable to log out");
  expect(result.current.user).toEqual(user);
});
