import React from "react";
import { render, screen, fireEvent } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Routes, Route } from "react-router-dom";
import CreatorProfileForm from "./CreatorProfileForm";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const profile = {
  id: 7,
  displayName: "Ona",
  city: "Vilnius",
  description: "Painter",
};
const setUser = jest.fn();

function renderProfile(user = profile, isLoading = false) {
  useAuth.mockReturnValue({ user, isLoading, setUser });
  return render(
    <MemoryRouter initialEntries={["/users/7/edit"]}>
      <Routes>
        <Route path="/users/:id/edit" element={<CreatorProfileForm />} />
        <Route path="/users/7" element={<p>Public profile</p>} />
      </Routes>
    </MemoryRouter>
  );
}

beforeEach(() => {
  global.fetch = jest.fn(() => jsonResponse(profile));
});

it.each([
  [null, true, "Checking your session..."],
  [null, false, "You must be logged in to edit a profile."],
  [{ id: 8 }, false, "You can only edit your own profile."],
])(
  "prevents editing for user %j with session loading %s",
  async (user, loading, message) => {
    renderProfile(user, loading);
    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Save profile" })
    ).not.toBeInTheDocument();
  }
);

it.each([
  [404, "Profile not found"],
  [500, "Unable to load the profile. Please try again."],
])("explains a %i on profile load", async (status, message) => {
  global.fetch.mockImplementationOnce(() => jsonResponse({}, status));
  renderProfile();
  expect(await screen.findByText(message)).toBeInTheDocument();
});

it("cancels the profile request when leaving the editor", () => {
  global.fetch.mockImplementationOnce(() => new Promise(() => {}));
  const { unmount } = renderProfile();
  expect(screen.getByRole("status")).toHaveTextContent("Loading profile");
  const { signal } = global.fetch.mock.calls[0][1];
  unmount();
  expect(signal.aborted).toBe(true);
});

it("trims edits, refreshes the session and opens the updated profile", async () => {
  const user = userEvent.setup();
  const saved = { ...profile, city: "Kaunas" };
  global.fetch
    .mockImplementationOnce(() => jsonResponse(profile))
    .mockImplementationOnce(() => jsonResponse(saved));
  renderProfile();
  const city = await screen.findByLabelText("City");
  expect(city).toHaveValue("Vilnius");
  await user.clear(city);
  await user.type(city, " Kaunas ");
  await user.click(screen.getByRole("button", { name: "Save profile" }));
  expect(await screen.findByText("Public profile")).toBeInTheDocument();
  const [url, request] = global.fetch.mock.calls[1];
  expect(url).toBe("/api/users/7");
  expect(request.method).toBe("PUT");
  expect(JSON.parse(request.body)).toEqual({
    displayName: "Ona",
    city: "Kaunas",
    description: "Painter",
  });
  expect(setUser).toHaveBeenCalledWith(saved);
});

it.each([
  [401, {}, /session has expired/i],
  [403, {}, /only update your own profile/i],
  [400, { message: "Name taken" }, /Name taken/],
  [
    400,
    { errors: { city: ["Invalid city"], displayName: ["Missing name"] } },
    /Invalid city Missing name/,
  ],
  [500, null, /Unable to save/],
])("handles a rejected save (%i, %j)", async (status, body, message) => {
  const user = userEvent.setup();
  renderProfile();
  const save = await screen.findByRole("button", { name: "Save profile" });
  global.fetch.mockImplementationOnce(() => jsonResponse(body, status));
  await user.click(save);
  expect(await screen.findByRole("alert")).toHaveTextContent(message);
  if (status === 401) expect(setUser).toHaveBeenCalledWith(null);
  else expect(setUser).not.toHaveBeenCalled();
  expect(save).toBeEnabled();
});

it("keeps edits after a lost connection and clears the error on input", async () => {
  renderProfile();
  const city = await screen.findByLabelText("City");
  fireEvent.change(city, { target: { value: "Kaunas" } });
  global.fetch.mockRejectedValueOnce(new Error("offline"));
  fireEvent.click(screen.getByText("Save profile"));
  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Unable to connect"
  );
  expect(city).toHaveValue("Kaunas");
  fireEvent.change(city, { target: { value: "Klaipeda" } });
  expect(screen.queryByRole("alert")).not.toBeInTheDocument();
});
