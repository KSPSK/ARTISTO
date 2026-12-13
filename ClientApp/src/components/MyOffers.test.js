import React from "react";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import MyOffers from "./MyOffers";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const ona = { id: 1, displayName: "Ona" };

// An offer Ona received on her artwork.
const receivedOffer = {
  id: 5,
  artworkListingId: 3,
  artworkTitle: "Sunset over Vilnius",
  listingPrice: 150,
  amount: 100,
  message: "Would you take 100?",
  status: "Pending",
  counterAmount: null,
  counterMessage: null,
  buyerDisplayName: "Rasa",
  sellerDisplayName: "Ona",
  orderId: null,
  createdAtUtc: "2026-12-01T10:00:00Z",
};

// An offer Ona sent to another seller.
const sentOffer = {
  ...receivedOffer,
  id: 6,
  artworkListingId: 4,
  artworkTitle: "Morning fog",
  listingPrice: 90,
  amount: 70,
  message: null,
  buyerDisplayName: "Ona",
  sellerDisplayName: "Geronimo",
};

const actionButtons = ["Accept", "Counter", "Decline"];

function signIn(currentUser) {
  useAuth.mockReturnValue({ user: currentUser, isLoading: false });
}

// Answers list requests by role and offer actions with `respond(action)`.
function mockOffers({
  seller = [receivedOffer],
  buyer = [sentOffer],
  respond,
} = {}) {
  global.fetch = jest.fn((url, options) => {
    if (options?.method === "POST") {
      return respond(url.split("/").pop(), options);
    }
    return jsonResponse(url.endsWith("role=buyer") ? buyer : seller);
  });
}

function renderPage() {
  return render(
    <MemoryRouter>
      <MyOffers />
    </MemoryRouter>
  );
}

async function offerItem(title) {
  const link = await screen.findByRole("link", { name: title });
  return link.closest("li");
}

function postCalls() {
  return global.fetch.mock.calls.filter(
    ([, options]) => options?.method === "POST"
  );
}

async function openSentTab(user) {
  await screen.findByRole("link", { name: "Sunset over Vilnius" });
  await user.click(screen.getByRole("tab", { name: "Sent" }));
}

it("asks visitors to log in and loads nothing", () => {
  signIn(null);
  global.fetch = jest.fn();

  renderPage();

  expect(screen.getByText("Log in to see your offers.")).toBeInTheDocument();
  expect(global.fetch).not.toHaveBeenCalled();
});

describe("received offers", () => {
  it("are shown first with the buyer, prices, message and seller actions", async () => {
    signIn(ona);
    mockOffers();

    renderPage();

    const offer = await offerItem("Sunset over Vilnius");
    expect(global.fetch).toHaveBeenCalledWith(
      "/api/offers?role=seller",
      expect.anything()
    );
    expect(screen.getByRole("tab", { name: "Received" })).toHaveAttribute(
      "aria-selected",
      "true"
    );
    expect(
      within(offer).getByRole("link", { name: "Sunset over Vilnius" })
    ).toHaveAttribute("href", "/listings/3");
    expect(
      within(offer).getByText("From: Rasa", { exact: false })
    ).toBeInTheDocument();
    expect(within(offer).getByText(/Listed at 150,00/)).toBeInTheDocument();
    expect(within(offer).getByText(/^100,00/)).toBeInTheDocument();
    expect(within(offer).getByText("Pending")).toBeInTheDocument();
    expect(
      within(offer).getByText('"Would you take 100?"')
    ).toBeInTheDocument();
    for (const name of actionButtons) {
      expect(within(offer).getByRole("button", { name })).toBeInTheDocument();
    }
  });

  it("are declined in place", async () => {
    const user = userEvent.setup();
    signIn(ona);
    mockOffers({
      respond: () => jsonResponse({ ...receivedOffer, status: "Declined" }),
    });
    renderPage();

    const offer = await offerItem("Sunset over Vilnius");
    await user.click(within(offer).getByRole("button", { name: "Decline" }));

    expect(await within(offer).findByText("Declined")).toBeInTheDocument();
    expect(postCalls()[0][0]).toBe("/api/offers/5/decline");
    for (const name of actionButtons) {
      expect(
        within(offer).queryByRole("button", { name })
      ).not.toBeInTheDocument();
    }
  });

  it("can get a counter-offer with a price and a trimmed message", async () => {
    const user = userEvent.setup();
    signIn(ona);
    mockOffers({
      respond: () =>
        jsonResponse({
          ...receivedOffer,
          status: "Countered",
          counterAmount: 130,
          counterMessage: "130 is my lowest.",
        }),
    });
    renderPage();

    const offer = await offerItem("Sunset over Vilnius");
    await user.click(within(offer).getByRole("button", { name: "Counter" }));
    await user.type(within(offer).getByLabelText("Your price (EUR)"), "130");
    await user.type(
      within(offer).getByLabelText("Message (optional)"),
      "  130 is my lowest.  "
    );
    await user.click(
      within(offer).getByRole("button", { name: "Send counter-offer" })
    );

    const [[url, options]] = postCalls();
    expect(url).toBe("/api/offers/5/counter");
    expect(JSON.parse(options.body)).toEqual({
      amount: 130,
      message: "130 is my lowest.",
    });
    expect(await within(offer).findByText("Counter-offer")).toBeInTheDocument();
    expect(within(offer).getByText(/130,00/)).toBeInTheDocument();
    expect(
      within(offer).queryByLabelText("Your price (EUR)")
    ).not.toBeInTheDocument();
  });

  it("close the counter-offer form without sending when cancelled", async () => {
    const user = userEvent.setup();
    signIn(ona);
    mockOffers();
    renderPage();

    const offer = await offerItem("Sunset over Vilnius");
    await user.click(within(offer).getByRole("button", { name: "Counter" }));
    await user.click(within(offer).getByRole("button", { name: "Cancel" }));

    expect(
      within(offer).getByRole("button", { name: "Counter" })
    ).toBeInTheDocument();
    expect(postCalls()).toHaveLength(0);
  });

  it("reload the whole list after accepting, because other offers are declined", async () => {
    const user = userEvent.setup();
    signIn(ona);
    let loads = 0;
    global.fetch = jest.fn((url, options) => {
      if (options?.method === "POST") {
        return jsonResponse({ ...receivedOffer, status: "Accepted" });
      }
      loads += 1;
      return jsonResponse(
        loads === 1
          ? [receivedOffer]
          : [{ ...receivedOffer, status: "Accepted", orderId: 12 }]
      );
    });
    renderPage();

    const offer = await offerItem("Sunset over Vilnius");
    await user.click(within(offer).getByRole("button", { name: "Accept" }));

    expect(
      await screen.findByRole("link", { name: "View order" })
    ).toHaveAttribute("href", "/orders/12");
    expect(postCalls()[0][0]).toBe("/api/offers/5/accept");
    expect(loads).toBe(2);
    expect(screen.getByText("Accepted")).toBeInTheDocument();
  });

  it.each([
    [403, {}, "You are not allowed to do this for this offer."],
    [
      409,
      { message: "This offer is no longer open." },
      "This offer is no longer open.",
    ],
  ])(
    "show an error when the server answers %s",
    async (statusCode, body, message) => {
      const user = userEvent.setup();
      signIn(ona);
      mockOffers({ respond: () => jsonResponse(body, statusCode) });
      renderPage();

      const offer = await offerItem("Sunset over Vilnius");
      await user.click(within(offer).getByRole("button", { name: "Decline" }));

      expect(await within(offer).findByRole("alert")).toHaveTextContent(
        message
      );
      expect(within(offer).getByText("Pending")).toBeInTheDocument();
    }
  );

  it("say when no one has made an offer yet", async () => {
    signIn(ona);
    mockOffers({ seller: [] });

    renderPage();

    expect(
      await screen.findByText("No one has made an offer on your artwork yet.")
    ).toBeInTheDocument();
  });
});

describe("sent offers", () => {
  it("show the seller and no actions while the offer is pending", async () => {
    const user = userEvent.setup();
    signIn(ona);
    mockOffers();
    renderPage();

    await openSentTab(user);

    const offer = await offerItem("Morning fog");
    expect(global.fetch).toHaveBeenLastCalledWith(
      "/api/offers?role=buyer",
      expect.anything()
    );
    expect(
      within(offer).getByText("Seller: Geronimo", { exact: false })
    ).toBeInTheDocument();
    expect(within(offer).queryByRole("button")).not.toBeInTheDocument();
  });

  it("let the buyer accept or decline a counter-offer", async () => {
    const user = userEvent.setup();
    signIn(ona);
    const countered = {
      ...sentOffer,
      status: "Countered",
      counterAmount: 80,
      counterMessage: "Meet me at 80.",
    };
    mockOffers({
      buyer: [countered],
      respond: () => jsonResponse({ ...countered, status: "Declined" }),
    });
    renderPage();
    await openSentTab(user);

    const offer = await offerItem("Morning fog");
    expect(within(offer).getByText(/"Meet me at 80\."/)).toBeInTheDocument();
    expect(
      within(offer).getByRole("button", { name: /^Accept 80,00/ })
    ).toBeInTheDocument();
    expect(
      within(offer).queryByRole("button", { name: "Counter" })
    ).not.toBeInTheDocument();

    await user.click(within(offer).getByRole("button", { name: "Decline" }));

    expect(postCalls()[0][0]).toBe("/api/offers/6/decline");
    expect(await within(offer).findByText("Declined")).toBeInTheDocument();
  });

  it("suggest exploring art when the user has not made any offers", async () => {
    const user = userEvent.setup();
    signIn(ona);
    mockOffers({ buyer: [] });
    renderPage();

    await openSentTab(user);

    expect(
      await screen.findByText("You have not made any offers yet.", {
        exact: false,
      })
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Explore art" })).toHaveAttribute(
      "href",
      "/artworklistings"
    );
  });
});

it("lets the user try loading again after an error", async () => {
  const user = userEvent.setup();
  signIn(ona);
  let loads = 0;
  global.fetch = jest.fn(() => {
    loads += 1;
    return loads === 1
      ? jsonResponse({ message: "Server error." }, 500)
      : jsonResponse([receivedOffer]);
  });
  renderPage();

  expect(
    await screen.findByText("Unable to load your offers.")
  ).toBeInTheDocument();
  await user.click(screen.getByRole("button", { name: "Try again" }));

  expect(await offerItem("Sunset over Vilnius")).toBeInTheDocument();
});
