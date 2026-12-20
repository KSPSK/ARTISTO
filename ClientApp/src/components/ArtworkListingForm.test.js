import React from "react";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import ArtworkListingForm from "./ArtworkListingForm";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const createdListing = { id: 5, title: "Sunset over Vilnius" };

// What the edit form loads once the listing exists.
const savedListing = {
  id: 5,
  userId: 1,
  title: "Sunset over Vilnius",
  creatorName: "Ona",
  description: "Oil on canvas.",
  price: 40,
  category: "DigitalArt",
  localPickupAvailable: true,
  imageUrl: null,
};

const megabyte = 1024 * 1024;

function pngOfSize(bytes) {
  return new File([new ArrayBuffer(bytes)], "sunset.png", {
    type: "image/png",
  });
}

function ListingPage() {
  const location = useLocation();

  return (
    <>
      <p>Listing page</p>
      <p>{location.state?.message}</p>
    </>
  );
}

function renderForm(path = "/listings/new") {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/listings/new" element={<ArtworkListingForm />} />
        <Route path="/listings/:id/edit" element={<ArtworkListingForm />} />
        <Route path="/listings/:id" element={<ListingPage />} />
        <Route path="/artworklistings" element={<ListingPage />} />
      </Routes>
    </MemoryRouter>
  );
}

// Creates the listing, answers the image upload with `upload` and returns the
// saved listing for every other request.
function mockImageUpload(upload) {
  global.fetch = jest.fn((url, options) => {
    if (url.endsWith("/image")) return upload();
    if (options?.method === "POST") return jsonResponse(createdListing, 201);
    return jsonResponse(savedListing);
  });
}

function listingCreations() {
  return global.fetch.mock.calls.filter(
    ([url, options]) =>
      url === "/api/artworklistings" && options?.method === "POST"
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
  URL.createObjectURL = jest.fn(() => "blob:preview");
  URL.revokeObjectURL = jest.fn();
});

describe("deleting a listing", () => {
  afterEach(() => jest.restoreAllMocks());

  it("returns to the gallery after the owner deletes a listing", async () => {
    const user = userEvent.setup();
    jest.spyOn(window, "confirm").mockReturnValue(true);
    global.fetch = jest.fn((url, options) =>
      options?.method === "DELETE"
        ? jsonResponse(undefined, 204)
        : jsonResponse(savedListing)
    );
    renderForm("/listings/5/edit");

    const button = await screen.findByRole("button", {
      name: "Delete Listing",
    });
    await user.click(button);

    expect(global.fetch).toHaveBeenCalledWith("/api/artworklistings/5", {
      method: "DELETE",
    });
    expect(await screen.findByText("Listing deleted.")).toBeInTheDocument();
  });

  it("shows the server's reason when deletion is rejected", async () => {
    const user = userEvent.setup();
    const message = "Invalid listing request.";
    jest.spyOn(window, "confirm").mockReturnValue(true);
    global.fetch = jest.fn((url, options) =>
      options?.method === "DELETE"
        ? jsonResponse({ message }, 400)
        : jsonResponse(savedListing)
    );
    renderForm("/listings/5/edit");

    const button = await screen.findByRole("button", {
      name: "Delete Listing",
    });
    await user.click(button);

    expect(await screen.findByText(message)).toBeInTheDocument();
  });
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

describe("the image upload fails after the listing is created", () => {
  const image = new File(["image"], "sunset.png", { type: "image/png" });

  async function createWithImage(user) {
    renderForm();
    await fillForm(user);
    await user.upload(screen.getByLabelText("Image"), image);
    await submit(user);
  }

  it("opens the new listing for editing and shows the server's reason", async () => {
    const user = userEvent.setup();
    mockImageUpload(() =>
      jsonResponse({ message: "The image file is empty." }, 400)
    );

    await createWithImage(user);

    expect(
      await screen.findByRole("heading", { name: "Edit listing" })
    ).toBeInTheDocument();
    expect(screen.getByRole("alert")).toHaveTextContent(
      "The image file is empty."
    );
    expect(screen.getByLabelText("Title")).toHaveValue("Sunset over Vilnius");
    expect(screen.queryByText("Listing page")).not.toBeInTheDocument();
    expect(global.fetch).toHaveBeenLastCalledWith(
      "/api/artworklistings/5",
      expect.anything()
    );
  });

  it("says the listing was saved when the server gives no reason", async () => {
    const user = userEvent.setup();
    mockImageUpload(() => jsonResponse(null, 500));

    await createWithImage(user);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The listing was saved, but the image was not uploaded."
    );
    expect(
      screen.getByRole("heading", { name: "Edit listing" })
    ).toBeInTheDocument();
  });

  it("updates the same listing when the image is chosen again", async () => {
    const user = userEvent.setup();
    const upload = jest
      .fn()
      .mockImplementationOnce(() => jsonResponse(null, 500))
      .mockImplementation(() => jsonResponse(savedListing));
    mockImageUpload(upload);
    await createWithImage(user);
    await screen.findByRole("heading", { name: "Edit listing" });

    await user.upload(screen.getByLabelText("Image"), image);
    await user.click(screen.getByRole("button", { name: "Save changes" }));

    expect(await screen.findByText("Listing updated.")).toBeInTheDocument();
    expect(listingCreations()).toHaveLength(1);
    expect(global.fetch).toHaveBeenCalledWith(
      "/api/artworklistings/5",
      expect.objectContaining({ method: "PUT" })
    );
    expect(upload).toHaveBeenCalledTimes(2);
  });

  it("does not create the listing twice when the upload cannot reach the server", async () => {
    const user = userEvent.setup();
    const upload = jest
      .fn()
      .mockImplementationOnce(() => Promise.reject(new TypeError("Failed")))
      .mockImplementation(() => jsonResponse(savedListing));
    mockImageUpload(upload);

    await createWithImage(user);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Failed to connect to the server. Please try again."
    );
    expect(
      screen.getByRole("heading", { name: "Create listing" })
    ).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Save changes" }));

    expect(await screen.findByText("Listing updated.")).toBeInTheDocument();
    expect(listingCreations()).toHaveLength(1);
  });
});

describe("choosing an image", () => {
  it("rejects a file that is not a JPEG, PNG or WebP image", async () => {
    // Lets the file past the picker's filter, as drag and drop does.
    const user = userEvent.setup({ applyAccept: false });
    const pdf = new File(["text"], "notes.pdf", { type: "application/pdf" });
    renderForm();
    const input = screen.getByLabelText("Image");

    await user.upload(input, pdf);

    expect(screen.getByRole("alert")).toHaveTextContent(
      "Choose a JPEG, PNG, or WebP image."
    );
    expect(input.files).toHaveLength(0);
    expect(screen.queryByAltText("Selected artwork")).not.toBeInTheDocument();
  });

  it("rejects an image larger than 5 MB", async () => {
    const user = userEvent.setup();
    renderForm();
    const input = screen.getByLabelText("Image");

    await user.upload(input, pngOfSize(5 * megabyte + 1));

    expect(screen.getByRole("alert")).toHaveTextContent(
      "The image must be 5 MB or smaller."
    );
    expect(input.files).toHaveLength(0);
    expect(screen.queryByAltText("Selected artwork")).not.toBeInTheDocument();
  });

  it("accepts an image of exactly 5 MB and shows its preview", async () => {
    const user = userEvent.setup();
    renderForm();
    const input = screen.getByLabelText("Image");

    await user.upload(input, pngOfSize(5 * megabyte));

    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(input.files).toHaveLength(1);
    expect(screen.getByAltText("Selected artwork")).toHaveAttribute(
      "src",
      "blob:preview"
    );
  });

  it("clears the message when a valid image is chosen next", async () => {
    const user = userEvent.setup();
    renderForm();
    const input = screen.getByLabelText("Image");
    await user.upload(input, pngOfSize(5 * megabyte + 1));

    await user.upload(input, pngOfSize(megabyte));

    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByAltText("Selected artwork")).toBeInTheDocument();
  });

  it("creates the listing without uploading a rejected file", async () => {
    const user = userEvent.setup();
    renderForm();
    await fillForm(user);
    await user.upload(
      screen.getByLabelText("Image"),
      pngOfSize(5 * megabyte + 1)
    );

    await submit(user);

    expect(await screen.findByText("Listing created.")).toBeInTheDocument();
    expect(global.fetch).toHaveBeenCalledTimes(1);
    expect(listingCreations()).toHaveLength(1);
  });
});

describe("the visitor is not logged in", () => {
  it("waits while the session is checked", () => {
    useAuth.mockReturnValue({ user: null, isLoading: true, setUser });

    renderForm();

    expect(screen.getByRole("status")).toHaveTextContent(
      "Checking your session..."
    );
    expect(screen.queryByLabelText("Title")).not.toBeInTheDocument();
  });

  it("asks the visitor to log in instead of showing the form", () => {
    useAuth.mockReturnValue({ user: null, isLoading: false, setUser });

    renderForm();

    expect(
      screen.getByRole("heading", { name: "Create listing" })
    ).toBeInTheDocument();
    expect(
      screen.getByText("You must be logged in to create or edit a listing.")
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Log in" })).toHaveAttribute(
      "href",
      "/login"
    );
    expect(screen.queryByLabelText("Title")).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Create Listing" })
    ).not.toBeInTheDocument();
    expect(global.fetch).not.toHaveBeenCalled();
  });
});

describe("editing a saved listing", () => {
  afterEach(() => jest.restoreAllMocks());

  it.each([404, 500])(
    "can retry after a %i when opening the editor",
    async (status) => {
      const user = userEvent.setup();
      global.fetch
        .mockImplementationOnce(() => jsonResponse({}, status))
        .mockImplementationOnce(() => jsonResponse(savedListing));
      renderForm("/listings/5/edit");
      expect(await screen.findByRole("alert")).toHaveTextContent(
        status === 404 ? "Listing not found" : "Failed to load the listing"
      );
      await user.click(screen.getByText("Try again"));
      expect(await screen.findByLabelText("Title")).toHaveValue(
        savedListing.title
      );
    }
  );

  it.each([null, 2])(
    "blocks edits when the listing owner is %s",
    async (userId) => {
      global.fetch.mockImplementationOnce(() =>
        jsonResponse({ ...savedListing, userId })
      );
      renderForm("/listings/5/edit");
      expect(
        await screen.findByText("You can only edit your own listings.")
      ).toBeInTheDocument();
      expect(screen.queryByLabelText("Title")).not.toBeInTheDocument();
    }
  );

  it("keeps the editor open when deletion is cancelled", async () => {
    const user = userEvent.setup();
    jest.spyOn(window, "confirm").mockReturnValue(false);
    global.fetch.mockImplementationOnce(() => jsonResponse(savedListing));
    renderForm("/listings/5/edit");
    await user.click(await screen.findByText("Delete Listing"));
    expect(global.fetch).toHaveBeenCalledTimes(1);
    expect(screen.getByLabelText("Title")).toHaveValue(savedListing.title);
  });

  it.each([
    [401, /session has expired/i],
    [403, /only delete your own listings/i],
    [404, /may have been deleted/i],
    [400, /Failed to delete the listing/],
  ])("explains a %i when deleting a listing", async (status, message) => {
    const user = userEvent.setup();
    jest.spyOn(window, "confirm").mockReturnValue(true);
    global.fetch
      .mockImplementationOnce(() => jsonResponse(savedListing))
      .mockImplementationOnce(() => jsonResponse({}, status));
    renderForm("/listings/5/edit");
    await user.click(await screen.findByText("Delete Listing"));
    expect(await screen.findByText(message)).toBeInTheDocument();
    if (status === 401) expect(setUser).toHaveBeenCalledWith(null);
  });

  it("handles a change in ownership while editing", async () => {
    const user = userEvent.setup();
    global.fetch
      .mockImplementationOnce(() => jsonResponse(savedListing))
      .mockImplementationOnce(() => jsonResponse({}, 403));
    renderForm("/listings/5/edit");
    await user.click(await screen.findByText("Save changes"));
    expect(
      await screen.findByText(/only update your own listings/i)
    ).toBeInTheDocument();
    expect(screen.getByLabelText("Title")).toHaveValue(savedListing.title);
  });

  it.each([
    [204, "Listing updated."],
    [500, "The listing was saved, but the image was not removed."],
  ])(
    "saves the listing before removing its image (DELETE returns %i)",
    async (status, message) => {
      const user = userEvent.setup();
      const listing = {
        ...savedListing,
        imageUrl: "/api/artworklistings/5/image",
      };
      global.fetch
        .mockImplementationOnce(() => jsonResponse(listing))
        .mockImplementationOnce(() => jsonResponse(listing))
        .mockImplementationOnce(() => jsonResponse(null, status));
      renderForm("/listings/5/edit");
      await user.click(await screen.findByLabelText("Remove current image"));
      await user.click(screen.getByText("Save changes"));
      expect(await screen.findByText(message)).toBeInTheDocument();
      expect(global.fetch).toHaveBeenNthCalledWith(
        2,
        "/api/artworklistings/5",
        expect.objectContaining({ method: "PUT" })
      );
      expect(global.fetch).toHaveBeenNthCalledWith(3, listing.imageUrl, {
        method: "DELETE",
      });
    }
  );
});
