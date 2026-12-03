import React from "react";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import ArtworkListingForm from "./ArtworkListingForm";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const createdListing = { id: 5, title: "Sunset over Vilnius" };

function ListingPage() {
  const location = useLocation();

  return (
    <>
      <p>Listing page</p>
      <p>{location.state?.message}</p>
    </>
  );
}

function renderForm() {
  return render(
    <MemoryRouter initialEntries={["/listings/new"]}>
      <Routes>
        <Route path="/listings/new" element={<ArtworkListingForm />} />
        <Route path="/listings/:id" element={<ListingPage />} />
      </Routes>
    </MemoryRouter>
  );
}

async function fillForm(user, { title = "Sunset over Vilnius" } = {}) {
  if (title) {
    await user.type(screen.getByLabelText("Title"), title);
  }

  await user.type(screen.getByLabelText("Creator Name"), "Ona");
  await user.type(screen.getByLabelText("Description"), "Oil on canvas.");
  await user.type(screen.getByLabelText("Price (€)"), "40");
  await user.selectOptions(screen.getByLabelText("Category"), "Digital art");
  await user.click(screen.getByLabelText("Local Pickup Available"));
}

function submit(user) {
  return user.click(screen.getByRole("button", { name: "Create Listing" }));
}

let setUser;

beforeEach(() => {
  setUser = jest.fn();
  useAuth.mockReturnValue({ user: { id: 1 }, isLoading: false, setUser });
  global.fetch = jest.fn(() => jsonResponse(createdListing, 201));
});

describe("creating a listing successfully", () => {
  it("sends the entered details and opens the new listing", async () => {
    const user = userEvent.setup();
    renderForm();
    await fillForm(user);

    await submit(user);

    expect(await screen.findByText("Listing page")).toBeInTheDocument();
    expect(screen.getByText("Listing created.")).toBeInTheDocument();
    expect(global.fetch).toHaveBeenCalledTimes(1);
    const [url, options] = global.fetch.mock.calls[0];
    expect(url).toBe("/api/artworklistings");
    expect(options.method).toBe("POST");
    expect(JSON.parse(options.body)).toEqual({
      title: "Sunset over Vilnius",
      creatorName: "Ona",
      description: "Oil on canvas.",
      price: 40,
      category: "DigitalArt",
      localPickupAvailable: true,
    });
  });

  it("uploads the chosen image to the new listing", async () => {
    const user = userEvent.setup();
    const image = new File(["image"], "sunset.png", { type: "image/png" });
    URL.createObjectURL = jest.fn(() => "blob:preview");
    URL.revokeObjectURL = jest.fn();
    renderForm();
    await fillForm(user);
    await user.upload(screen.getByLabelText("Image"), image);

    await submit(user);

    expect(await screen.findByText("Listing created.")).toBeInTheDocument();
    expect(global.fetch).toHaveBeenCalledTimes(2);
    const [url, options] = global.fetch.mock.calls[1];
    expect(url).toBe("/api/artworklistings/5/image");
    expect(options.method).toBe("POST");
    expect(options.body.get("image")).toBe(image);
  });

  it("locks the form while the listing is being saved", async () => {
    const user = userEvent.setup();
    let finishSaving;
    global.fetch = jest.fn(
      () =>
        new Promise((resolve) => {
          finishSaving = () => resolve(jsonResponse(createdListing, 201));
        })
    );
    renderForm();
    await fillForm(user);

    await submit(user);

    const saving = await screen.findByRole("button", { name: "Saving..." });
    expect(saving).toBeDisabled();
    expect(screen.getByLabelText("Title")).toBeDisabled();

    finishSaving();

    expect(await screen.findByText("Listing page")).toBeInTheDocument();
    expect(global.fetch).toHaveBeenCalledTimes(1);
  });
});

describe("a required field is not filled in", () => {
  it("shows the server's validation message and stays on the form", async () => {
    const user = userEvent.setup();
    global.fetch = jest.fn(() =>
      jsonResponse({ errors: { Title: ["The Title field is required."] } }, 400)
    );
    renderForm();
    await fillForm(user, { title: "" });

    await submit(user);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The Title field is required."
    );
    expect(JSON.parse(global.fetch.mock.calls[0][1].body).title).toBe("");
    expect(screen.queryByText("Listing page")).not.toBeInTheDocument();
    expect(screen.getByLabelText("Creator Name")).toHaveValue("Ona");
    expect(
      screen.getByRole("button", { name: "Create Listing" })
    ).toBeEnabled();
  });

  it("lists every missing field when several are empty", async () => {
    const user = userEvent.setup();
    global.fetch = jest.fn(() =>
      jsonResponse(
        {
          errors: {
            Title: ["The Title field is required."],
            CreatorName: ["The CreatorName field is required."],
          },
        },
        400
      )
    );
    renderForm();

    await submit(user);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The Title field is required. The CreatorName field is required."
    );
  });

  it("clears the message when the missing field is filled in, then creates the listing", async () => {
    const user = userEvent.setup();
    global.fetch = jest
      .fn()
      .mockImplementationOnce(() =>
        jsonResponse(
          { errors: { Title: ["The Title field is required."] } },
          400
        )
      )
      .mockImplementation(() => jsonResponse(createdListing, 201));
    renderForm();
    await fillForm(user, { title: "" });
    await submit(user);
    await screen.findByRole("alert");

    await user.type(screen.getByLabelText("Title"), "Sunset over Vilnius");

    expect(screen.queryByRole("alert")).not.toBeInTheDocument();

    await submit(user);

    expect(await screen.findByText("Listing created.")).toBeInTheDocument();
  });
});

describe("the server fails", () => {
  it("shows an error and keeps the entered details after a server error", async () => {
    const user = userEvent.setup();
    global.fetch = jest.fn(() => jsonResponse(null, 500));
    renderForm();
    await fillForm(user);

    await submit(user);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Failed to save the listing. Please try again."
    );
    expect(screen.queryByText("Listing page")).not.toBeInTheDocument();
    expect(screen.getByLabelText("Title")).toHaveValue("Sunset over Vilnius");
    expect(screen.getByLabelText("Price (€)")).toHaveValue(40);
    expect(
      screen.getByRole("button", { name: "Create Listing" })
    ).toBeEnabled();
  });

  it("shows a connection error when the server cannot be reached", async () => {
    const user = userEvent.setup();
    global.fetch = jest.fn(() => Promise.reject(new TypeError("Failed")));
    renderForm();
    await fillForm(user);

    await submit(user);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Failed to connect to the server. Please try again."
    );
    expect(screen.getByLabelText("Title")).toHaveValue("Sunset over Vilnius");
  });

  it("creates the listing when the user tries again after a server error", async () => {
    const user = userEvent.setup();
    global.fetch = jest
      .fn()
      .mockImplementationOnce(() => jsonResponse(null, 500))
      .mockImplementation(() => jsonResponse(createdListing, 201));
    renderForm();
    await fillForm(user);
    await submit(user);
    await screen.findByRole("alert");

    await submit(user);

    expect(await screen.findByText("Listing created.")).toBeInTheDocument();
    expect(global.fetch).toHaveBeenCalledTimes(2);
  });

  it("asks the user to log in again when the session has expired", async () => {
    const user = userEvent.setup();
    global.fetch = jest.fn(() => jsonResponse(null, 401));
    renderForm();
    await fillForm(user);

    await submit(user);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Your session has expired. Please log in again."
    );
    expect(setUser).toHaveBeenCalledWith(null);
    expect(screen.queryByText("Listing page")).not.toBeInTheDocument();
  });
});
