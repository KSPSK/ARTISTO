import React from "react";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import AdminModeration from "./AdminModeration";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const admin = {
  id: 1,
  displayName: "Admin",
  username: "moderator",
  isAdmin: true,
};
const member = {
  id: 2,
  displayName: "Artist",
  username: "alice",
  isBlocked: false,
};
const listing = {
  id: 3,
  title: "Sunrise",
  creatorName: "Artist",
  status: "Available",
};
const originalFetch = global.fetch;

beforeEach(() => {
  global.fetch = jest.fn();
  useAuth.mockReturnValue({ user: admin, isLoading: false });
});

afterEach(() => {
  global.fetch = originalFetch;
});

function show(section = "users") {
  render(
    <MemoryRouter>
      <AdminModeration section={section} />
    </MemoryRouter>
  );
  return userEvent.setup();
}

test("does not request private data for non-admins", () => {
  useAuth.mockReturnValue({ user: member });
  show();
  expect(screen.getByText("This page is only for admins.")).toBeInTheDocument();
  expect(global.fetch).not.toHaveBeenCalled();
});

test("searches usernames and clears the filter", async () => {
  global.fetch.mockImplementation((url) =>
    jsonResponse(url.includes("?") ? [] : [admin, member])
  );
  const user = show();
  expect(await screen.findByText("@alice")).toBeInTheDocument();
  expect(screen.getAllByRole("button", { name: "Block" })).toHaveLength(1);
  await user.type(screen.getByRole("searchbox"), "A & B");
  await user.click(screen.getByRole("button", { name: "Search" }));
  expect(await screen.findByText("No users found.")).toBeInTheDocument();
  expect(global.fetch.mock.calls[1][0]).toBe(
    "/api/admin/users?search=A%20%26%20B"
  );
  await user.click(screen.getByText("Clear"));
  expect(await screen.findByText("@alice")).toBeInTheDocument();
});

test("requires confirmation and supports blocking and unblocking", async () => {
  global.fetch.mockImplementation((url, options) =>
    options.method ? jsonResponse(undefined, 204) : jsonResponse([member])
  );
  const user = show();
  await user.click(await screen.findByText("Block"));
  await user.click(screen.getByText("Cancel"));
  expect(global.fetch).toHaveBeenCalledTimes(1);
  await user.click(screen.getByText("Block"));
  await user.click(screen.getByText("Confirm block"));
  expect(await screen.findByText("Blocked")).toBeInTheDocument();
  await user.click(screen.getByText("Unblock"));
  await user.click(screen.getByText("Confirm unblock"));
  expect(await screen.findByText("Active")).toBeInTheDocument();
  expect(
    global.fetch.mock.calls
      .slice(1)
      .map(([url, options]) => [url, options.method, options.body])
  ).toEqual([
    ["/api/admin/users/2/blocked", "PUT", "true"],
    ["/api/admin/users/2/blocked", "PUT", "false"],
  ]);
});

test("keeps a listing on failure and removes it after successful retry", async () => {
  global.fetch
    .mockImplementationOnce(() => jsonResponse([listing]))
    .mockImplementationOnce(() => jsonResponse({}, 500))
    .mockImplementationOnce(() => jsonResponse(undefined, 204));
  const user = show("listings");
  await user.click(await screen.findByText("Remove"));
  await user.click(screen.getByText("Confirm remove"));
  expect(await screen.findByRole("alert")).toBeInTheDocument();
  expect(screen.getByText("Sunrise")).toBeInTheDocument();
  await user.click(screen.getByText("Confirm remove"));
  expect(await screen.findByText("No listings found.")).toBeInTheDocument();
  expect(global.fetch).toHaveBeenLastCalledWith("/api/admin/listings/3", {
    method: "DELETE",
  });
});
