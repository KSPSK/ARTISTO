import React from "react";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import ArtworkListingDetails from "./ArtworkListingDetails";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const buyer = { id: 1, displayName: "Ona" };
const seller = { id: 2, displayName: "Geronimo" };

const listing = {
  id: 3,
  title: "Sunset over Vilnius",
  description: "Oil on canvas.",
  price: 120,
  creatorName: "Geronimo",
  userId: seller.id,
  category: "DigitalArt",
  localPickupAvailable: true,
  status: "Available",
  imageUrl: null,
  isLiked: false,
  likeCount: 4,
  isSaved: false,
};

// Stands in for the pages the listing can send the user to.
function OtherPage({ name }) {
  const location = useLocation();

  return (
    <>
      <p>{name}</p>
      <p>{location.state?.message}</p>
      <p>{location.state?.listingsPath}</p>
    </>
  );
}

function renderListing(state) {
  return render(
    <MemoryRouter initialEntries={[{ pathname: "/listings/3", state }]}>
      <Routes>
        <Route path="/listings/:id" element={<ArtworkListingDetails />} />
        <Route
          path="/listings/:id/edit"
          element={<OtherPage name="Edit page" />}
        />
        <Route path="/login" element={<OtherPage name="Login page" />} />
        <Route path="/orders/:id" element={<OtherPage name="Order page" />} />
      </Routes>
    </MemoryRouter>
  );
}

function signIn(user) {
  useAuth.mockReturnValue({ user, isLoading: false });
}

// Answers the listing request with `data` and every like, favorite or order
// request with `action`.
function mockListingApi(
  data = listing,
  action = () => jsonResponse(null, 204)
) {
  global.fetch = jest.fn((url, options) =>
    options?.method ? action(url, options) : jsonResponse(data)
  );
}

function actionRequests() {
  return global.fetch.mock.calls.filter(([, options]) => options?.method);
}

// The rows of the details list as { label: value }.
function details() {
  const labels = screen.getAllByRole("term").map((term) => term.textContent);
  const values = screen
    .getAllByRole("definition")
    .map((value) => value.textContent);

  return Object.fromEntries(
    labels.map((label, index) => [label, values[index]])
  );
}

async function openListing({ as = buyer, data = listing, action, state } = {}) {
  signIn(as);
  mockListingApi(data, action);
  renderListing(state);
  await screen.findByRole("heading", { name: data.title });
}

beforeEach(() => {
  signIn(null);
  mockListingApi();
});

describe("loading the listing", () => {
  it("shows a loading message while the listing is requested", () => {
    global.fetch = jest.fn(() => new Promise(() => {}));

    renderListing();

    expect(screen.getByRole("status")).toHaveTextContent("Loading listing...");
    expect(global.fetch).toHaveBeenCalledWith(
      "/api/artworklistings/3",
      expect.anything()
    );
  });

  it("says the listing was not found and links back to the listings", async () => {
    global.fetch = jest.fn(() => jsonResponse(null, 404));

    renderListing();

    expect(
      await screen.findByRole("heading", { name: "Listing not found" })
    ).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Back to listings" })
    ).toHaveAttribute("href", "/artworklistings");
  });

  it("shows an error and loads the listing again after Try again", async () => {
    const user = userEvent.setup();
    global.fetch = jest
      .fn()
      .mockImplementationOnce(() => jsonResponse(null, 500))
      .mockImplementation(() => jsonResponse(listing));
    renderListing();

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Unable to load the listing. Please try again."
    );

    await user.click(screen.getByRole("button", { name: "Try again" }));

    expect(
      await screen.findByRole("heading", { name: "Sunset over Vilnius" })
    ).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("shows the same error when the server cannot be reached", async () => {
    global.fetch = jest.fn(() => Promise.reject(new TypeError("Failed")));

    renderListing();

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Unable to load the listing. Please try again."
    );
    expect(
      screen.getByRole("link", { name: "Back to listings" })
    ).toHaveAttribute("href", "/artworklistings");
  });
});

describe("listing information", () => {
  it("shows the artwork's details", async () => {
    await openListing();

    expect(screen.getByText(/^120,00\s€$/)).toBeInTheDocument();
    expect(details()).toEqual({
      Creator: "Geronimo",
      Category: "Digital art",
      "Local pickup": "Available",
      Status: "Available",
    });
    expect(screen.getByRole("link", { name: "Geronimo" })).toHaveAttribute(
      "href",
      "/users/2"
    );
    expect(screen.getByText("Oil on canvas.")).toBeInTheDocument();
    expect(screen.getByText("No image")).toBeInTheDocument();
  });

  it("shows the artwork's image when it has one", async () => {
    await openListing({
      data: { ...listing, imageUrl: "/api/artworklistings/3/image" },
    });

    expect(
      screen.getByRole("img", { name: "Sunset over Vilnius" })
    ).toHaveAttribute("src", "/api/artworklistings/3/image");
    expect(screen.queryByText("No image")).not.toBeInTheDocument();
  });

  it("shows the creator as plain text when the listing has no account", async () => {
    await openListing({ data: { ...listing, userId: null } });

    expect(details().Creator).toBe("Geronimo");
    expect(
      screen.queryByRole("link", { name: "Geronimo" })
    ).not.toBeInTheDocument();
  });

  it("handles an unknown category, no pickup and an empty description", async () => {
    await openListing({
      data: {
        ...listing,
        category: "Textile",
        localPickupAvailable: false,
        status: "Sold",
        description: "   ",
      },
    });

    expect(details()).toEqual({
      Creator: "Geronimo",
      Category: "Textile",
      "Local pickup": "Not available",
      Status: "Sold",
    });
    expect(screen.getByText("No description provided.")).toBeInTheDocument();
  });

  it("shows the message passed from the previous page", async () => {
    await openListing({ state: { message: "Listing created." } });

    expect(screen.getByText("Listing created.")).toBeInTheDocument();
  });

  it("links back to the search the visitor came from", async () => {
    await openListing({
      state: { listingsPath: "/artworklistings?category=Painting" },
    });

    expect(
      screen.getByRole("link", { name: "← Back to listings" })
    ).toHaveAttribute("href", "/artworklistings?category=Painting");
  });
});

describe("liking and saving", () => {
  it("sends a logged-out visitor to log in", async () => {
    const user = userEvent.setup();
    await openListing({ as: null });

    await user.click(screen.getByRole("button", { name: "Like (4)" }));

    expect(screen.getByText("Login page")).toBeInTheDocument();
    expect(actionRequests()).toHaveLength(0);
  });

  it("likes the listing and counts the like", async () => {
    const user = userEvent.setup();
    await openListing();

    await user.click(screen.getByRole("button", { name: "Like (4)" }));

    expect(
      await screen.findByRole("button", { name: "Unlike (5)", pressed: true })
    ).toBeInTheDocument();
    expect(actionRequests()).toEqual([
      ["/api/artworklistings/3/like", { method: "PUT" }],
    ]);
  });

  it("removes the like and lowers the count", async () => {
    const user = userEvent.setup();
    await openListing({ data: { ...listing, isLiked: true, likeCount: 5 } });

    await user.click(screen.getByRole("button", { name: "Unlike (5)" }));

    expect(
      await screen.findByRole("button", { name: "Like (4)", pressed: false })
    ).toBeInTheDocument();
    expect(actionRequests()).toEqual([
      ["/api/artworklistings/3/like", { method: "DELETE" }],
    ]);
  });

  it("saves the listing to favorites and removes it again", async () => {
    const user = userEvent.setup();
    await openListing();

    await user.click(screen.getByRole("button", { name: "Save to favorites" }));
    await user.click(
      await screen.findByRole("button", {
        name: "Remove from favorites",
        pressed: true,
      })
    );

    expect(
      await screen.findByRole("button", {
        name: "Save to favorites",
        pressed: false,
      })
    ).toBeInTheDocument();
    expect(actionRequests()).toEqual([
      ["/api/artworklistings/3/favorite", { method: "PUT" }],
      ["/api/artworklistings/3/favorite", { method: "DELETE" }],
    ]);
    expect(screen.getByRole("button", { name: "Like (4)" })).toBeEnabled();
  });

  it.each([
    ["Like (4)", "Unable to update like. Please try again."],
    ["Save to favorites", "Unable to update favorites. Please try again."],
  ])("shows an error when %s cannot be saved", async (button, message) => {
    const user = userEvent.setup();
    await openListing({ action: () => jsonResponse(null, 500) });

    await user.click(screen.getByRole("button", { name: button }));

    expect(await screen.findByRole("alert")).toHaveTextContent(message);
    expect(
      screen.getByRole("button", { name: button, pressed: false })
    ).toBeEnabled();
  });

  it("sends the user to log in when the session has expired", async () => {
    const user = userEvent.setup();
    await openListing({ action: () => jsonResponse(null, 401) });

    await user.click(screen.getByRole("button", { name: "Like (4)" }));

    expect(await screen.findByText("Login page")).toBeInTheDocument();
  });
});

describe("buying the artwork", () => {
  it("places an order with the pickup notes and opens it", async () => {
    const user = userEvent.setup();
    await openListing({ action: () => jsonResponse({ id: 9 }, 201) });

    await user.type(
      screen.getByLabelText("Pickup notes (optional)"),
      "  Saturday afternoon  "
    );
    await user.click(screen.getByRole("button", { name: "Buy now" }));

    expect(await screen.findByText("Order page")).toBeInTheDocument();
    expect(
      screen.getByText("Order placed! Arrange the pickup with the seller.")
    ).toBeInTheDocument();
    const [[url, options]] = actionRequests();
    expect(url).toBe("/api/orders");
    expect(options.method).toBe("POST");
    expect(JSON.parse(options.body)).toEqual({
      artworkListingId: 3,
      pickupNotes: "Saturday afternoon",
    });
  });

  it("sends no pickup notes when the field is left empty", async () => {
    const user = userEvent.setup();
    await openListing({ action: () => jsonResponse({ id: 9 }, 201) });

    await user.click(screen.getByRole("button", { name: "Buy now" }));

    await screen.findByText("Order page");
    expect(JSON.parse(actionRequests()[0][1].body).pickupNotes).toBeNull();
  });

  it("disables the button while the order is being placed", async () => {
    const user = userEvent.setup();
    await openListing({ action: () => new Promise(() => {}) });

    await user.click(screen.getByRole("button", { name: "Buy now" }));

    expect(
      screen.getByRole("button", { name: "Placing order..." })
    ).toBeDisabled();
  });

  it.each([
    [
      "the session has expired",
      () => jsonResponse(null, 401),
      "Please log in to buy this artwork.",
    ],
    [
      "the server gives a reason",
      () =>
        jsonResponse(
          {
            message:
              "This artwork listing is currently reserved and cannot be ordered.",
          },
          400
        ),
      "This artwork listing is currently reserved and cannot be ordered.",
    ],
    [
      "the server gives no reason",
      () => jsonResponse(null, 500),
      "Unable to place the order. Please try again.",
    ],
    [
      "the server cannot be reached",
      () => Promise.reject(new TypeError("Failed")),
      "Unable to connect to the server. Please try again.",
    ],
  ])("explains the failure when %s", async (_case, action, message) => {
    const user = userEvent.setup();
    await openListing({ action });

    await user.click(screen.getByRole("button", { name: "Buy now" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(message);
    expect(screen.queryByText("Order page")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Buy now" })).toBeEnabled();
  });
});

describe("who can buy, make an offer or edit", () => {
  it("lets a logged-in buyer buy or make an offer", async () => {
    await openListing();

    expect(screen.getByRole("button", { name: "Buy now" })).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Make an offer" })
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("link", { name: "Edit listing" })
    ).not.toBeInTheDocument();
  });

  it("lets the owner edit the listing instead of buying it", async () => {
    await openListing({ as: seller });

    expect(screen.getByRole("link", { name: "Edit listing" })).toHaveAttribute(
      "href",
      "/listings/3/edit"
    );
    expect(
      screen.queryByRole("button", { name: "Buy now" })
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Make an offer" })
    ).not.toBeInTheDocument();
  });

  it("keeps the search to return to when the owner opens the edit page", async () => {
    const user = userEvent.setup();
    await openListing({
      as: seller,
      state: { listingsPath: "/artworklistings?category=Painting" },
    });

    await user.click(screen.getByRole("link", { name: "Edit listing" }));

    expect(screen.getByText("Edit page")).toBeInTheDocument();
    expect(
      screen.getByText("/artworklistings?category=Painting")
    ).toBeInTheDocument();
  });

  it("asks a logged-out visitor to log in to buy", async () => {
    await openListing({ as: null });

    expect(
      screen.getByText(/to buy or make an offer on this artwork/)
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Log in" })).toHaveAttribute(
      "href",
      "/login"
    );
    expect(
      screen.queryByRole("button", { name: "Buy now" })
    ).not.toBeInTheDocument();
  });

  it.each([
    ["is reserved", { status: "Reserved" }],
    ["is sold", { status: "Sold" }],
    ["has no local pickup", { localPickupAvailable: false }],
    ["has no seller account", { userId: null }],
  ])("offers no buying when the listing %s", async (_case, change) => {
    await openListing({ data: { ...listing, ...change } });

    expect(
      screen.queryByRole("button", { name: "Buy now" })
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Make an offer" })
    ).not.toBeInTheDocument();
    expect(
      screen.queryByText(/to buy or make an offer on this artwork/)
    ).not.toBeInTheDocument();
  });
});
