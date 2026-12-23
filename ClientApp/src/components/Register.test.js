import React from "react";
import { render, screen, fireEvent } from "@testing-library/react";
import { MemoryRouter, Routes, Route } from "react-router-dom";
import Register from "./Register";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const setUser = jest.fn();
function renderRegister(isLoading = false) {
  useAuth.mockReturnValue({ isLoading, setUser });
  render(
    <MemoryRouter initialEntries={["/register"]}>
      <Routes>
        <Route path="/register" element={<Register />} />
        <Route path="/users/7" element={<p>New profile</p>} />
      </Routes>
    </MemoryRouter>
  );
}

function submitRegistration() {
  const fields = {
    Username: " ona ",
    Password: " secret ",
    "Display name": " Ona ",
    City: " Vilnius ",
    Description: " Painter ",
  };
  for (const [label, value] of Object.entries(fields)) {
    fireEvent.change(screen.getByLabelText(label), { target: { value } });
  }
  fireEvent.click(screen.getByRole("button", { name: "Create account" }));
}

beforeEach(() => {
  global.fetch = jest.fn();
});

it("waits for the session before displaying registration", () => {
  renderRegister(true);
  expect(screen.getByRole("status")).toHaveTextContent("Checking your session");
  expect(screen.queryByLabelText("Username")).not.toBeInTheDocument();
});

it("trims public fields, preserves the password and signs in the new creator", async () => {
  const account = { id: 7, username: "ona" };
  global.fetch.mockImplementationOnce(() => jsonResponse(account, 201));
  renderRegister();
  submitRegistration();
  expect(await screen.findByText("New profile")).toBeInTheDocument();
  expect(setUser).toHaveBeenCalledWith(account);
  const [url, request] = global.fetch.mock.calls[0];
  expect(url).toBe("/api/users/register");
  expect(request.method).toBe("POST");
  expect(JSON.parse(request.body)).toEqual({
    username: "ona",
    password: " secret ",
    displayName: "Ona",
    city: "Vilnius",
    description: "Painter",
  });
});

it.each([
  [409, { message: "Username taken" }, "Username taken"],
  [
    400,
    { errors: { city: ["City required"], username: ["Invalid username"] } },
    "City required Invalid username",
  ],
  [500, null, "Unable to register"],
])(
  "shows the registration error for %i and preserves input",
  async (status, body, message) => {
    global.fetch.mockImplementationOnce(() => jsonResponse(body, status));
    renderRegister();
    submitRegistration();
    expect(await screen.findByRole("alert")).toHaveTextContent(message);
    expect(screen.getByLabelText("Username")).toHaveValue(" ona ");
    expect(setUser).not.toHaveBeenCalled();
  }
);
it("allows retry after a network failure", async () => {
  global.fetch.mockRejectedValueOnce(new Error("offline"));
  renderRegister();
  submitRegistration();
  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Unable to connect"
  );
  expect(screen.getByRole("button", { name: "Create account" })).toBeEnabled();
});
