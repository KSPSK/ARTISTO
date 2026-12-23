import React from "react";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Routes, Route } from "react-router-dom";
import Favorites from "./Favorites";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const artwork = { id: 5, title: "Sunset", creatorName: "Ona", price: 40 };
function renderFavorites(user = { id: 1 }, isLoading = false) {
  useAuth.mockReturnValue({ user, isLoading });
  return render(
    <MemoryRouter initialEntries={["/favorites"]}>
      <Routes>
        <Route path="/favorites" element={<Favorites />} />
        <Route path="/login" element={<p>Login page</p>} />
      </Routes>
    </MemoryRouter>
  );
}

beforeEach(() => {
  global.fetch = jest.fn(() =>
    jsonResponse({ items: [artwork], totalCount: 1 })
  );
});

it("waits for the session before requesting favorites", () => {
  renderFavorites(null, true);
  expect(screen.getByRole("status")).toHaveTextContent("Checking your session");
  expect(global.fetch).not.toHaveBeenCalled();
});

it("redirects visitors to login", async () => {
  renderFavorites(null);
  expect(await screen.findByText("Login page")).toBeInTheDocument();
  expect(global.fetch).not.toHaveBeenCalled();
});

it.each([{ items: [], totalCount: 0 }, {}])(
  "offers a gallery link for an empty result %j",
  async (data) => {
    global.fetch.mockImplementationOnce(() => jsonResponse(data));
    renderFavorites();
    expect(
      await screen.findByRole("link", { name: "Browse artwork" })
    ).toHaveAttribute("href", "/artworklistings");
    expect(screen.queryByRole("navigation")).not.toBeInTheDocument();
  }
);
it("retries a failed request and shows the saved artwork", async () => {
  const user = userEvent.setup();
  global.fetch.mockImplementationOnce(() => jsonResponse({}, 500));
  renderFavorites();
  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Unable to load favorites"
  );
  await user.click(screen.getByText("Try again"));
  expect(
    await screen.findByRole("link", { name: "Open listing" })
  ).toHaveAttribute("href", "/listings/5");
  expect(screen.getByText("Ona")).toBeInTheDocument();
  expect(screen.queryByRole("alert")).not.toBeInTheDocument();
});

it("requests each page and disables navigation at both ends", async () => {
  const user = userEvent.setup();
  global.fetch.mockImplementation((url) =>
    jsonResponse({
      items: url.includes("page=2")
        ? [{ ...artwork, id: 6, title: "Morning" }]
        : [artwork],
      totalCount: 13,
    })
  );
  renderFavorites();
  expect(await screen.findByText("Previous")).toBeDisabled();
  await user.click(screen.getByText("Next"));
  expect(await screen.findByText("Morning")).toBeInTheDocument();
  expect(screen.getByText("Next")).toBeDisabled();
  await user.click(screen.getByText("Previous"));
  expect(await screen.findByText("Sunset")).toBeInTheDocument();
  expect(global.fetch.mock.calls.map(([url]) => url)).toEqual(
    [1, 2, 1].map((page) => `/api/users/me/favorites?page=${page}&pageSize=12`)
  );
});

it("aborts pending requests when leaving the page", () => {
  global.fetch.mockImplementationOnce(() => new Promise(() => {}));
  const { unmount } = renderFavorites();
  expect(screen.getByRole("status")).toHaveTextContent("Loading favorites");
  const { signal } = global.fetch.mock.calls[0][1];
  unmount();
  expect(signal.aborted).toBe(true);
});
