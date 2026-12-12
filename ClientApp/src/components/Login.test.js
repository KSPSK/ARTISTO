import React from "react";
import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import Login from "./Login";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const setUser = jest.fn();
const originalFetch = global.fetch;

function renderLogin() {
  return render(
    <MemoryRouter initialEntries={["/login"]}>
      <Routes>
        <Route path="/login" element={<Login />} />
        <Route path="/artworklistings" element={<p>Marketplace</p>} />
      </Routes>
    </MemoryRouter>
  );
}

async function fillForm(user) {
  await user.type(screen.getByLabelText("Username"), " artist ");
  await user.type(screen.getByLabelText("Password"), "Secret123!");
}

beforeEach(() => {
  jest.clearAllMocks();
  useAuth.mockReturnValue({ isLoading: false, setUser });
  global.fetch = jest.fn(() => jsonResponse({ id: 1, username: "artist" }));
});

afterEach(() => {
  global.fetch = originalFetch;
});

it("waits for the existing session before showing the form", () => {
  useAuth.mockReturnValue({ isLoading: true, setUser });
  renderLogin();
  expect(screen.getByRole("status")).toHaveTextContent("Checking your session");
  expect(screen.queryByLabelText("Username")).not.toBeInTheDocument();
  expect(global.fetch).not.toHaveBeenCalled();
});

it("logs in with a trimmed username, updates the session and navigates", async () => {
  const user = userEvent.setup();
  renderLogin();
  await fillForm(user);
  await user.click(screen.getByRole("button", { name: "LOG IN" }));
  expect(await screen.findByText("Marketplace")).toBeInTheDocument();
  expect(global.fetch).toHaveBeenCalledWith(
    "/api/users/login",
    expect.objectContaining({
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ username: "artist", password: "Secret123!" }),
    })
  );
  expect(setUser).toHaveBeenCalledWith({ id: 1, username: "artist" });
});

it("requires both credentials through native form validation", () => {
  renderLogin();
  expect(screen.getByLabelText("Username")).toBeRequired();
  expect(screen.getByLabelText("Username")).toBeInvalid();
  expect(screen.getByLabelText("Password")).toBeRequired();
  expect(screen.getByLabelText("Password")).toBeInvalid();
  expect(global.fetch).not.toHaveBeenCalled();
});

it.each([
  [401, "Invalid username or password."],
  [500, "Unable to log in. Please try again."],
])("shows an error for HTTP %s and allows retry", async (status, message) => {
  const user = userEvent.setup();
  global.fetch.mockImplementationOnce(() => jsonResponse({}, status));
  renderLogin();
  await fillForm(user);
  await user.click(screen.getByRole("button", { name: "LOG IN" }));
  expect(await screen.findByRole("alert")).toHaveTextContent(message);
  expect(setUser).not.toHaveBeenCalled();
  expect(screen.queryByText("Marketplace")).not.toBeInTheDocument();
  await user.click(screen.getByRole("button", { name: "LOG IN" }));
  expect(await screen.findByText("Marketplace")).toBeInTheDocument();
});

it("shows a network error and enables the form again", async () => {
  const user = userEvent.setup();
  global.fetch.mockRejectedValueOnce(new Error("Offline"));
  renderLogin();
  await fillForm(user);
  await user.click(screen.getByRole("button", { name: "LOG IN" }));
  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Unable to connect to the server. Please try again."
  );
  expect(screen.getByLabelText("Username")).toBeEnabled();
  expect(screen.getByRole("button", { name: "LOG IN" })).toBeEnabled();
  expect(setUser).not.toHaveBeenCalled();
});

it("prevents duplicate requests while login is pending", async () => {
  const user = userEvent.setup();
  let resolveLogin;
  global.fetch.mockImplementationOnce(
    () => new Promise((resolve) => (resolveLogin = resolve))
  );
  renderLogin();
  await fillForm(user);
  await user.click(screen.getByRole("button", { name: "LOG IN" }));
  const button = screen.getByRole("button", { name: "Logging in..." });
  expect(button).toBeDisabled();
  expect(screen.getByLabelText("Password")).toBeDisabled();
  await user.click(button);
  expect(global.fetch).toHaveBeenCalledTimes(1);
  await act(async () => resolveLogin(await jsonResponse({ id: 1 })));
  expect(await screen.findByText("Marketplace")).toBeInTheDocument();
});
