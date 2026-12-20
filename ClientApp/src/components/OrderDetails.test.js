import React from "react";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import OrderDetails from "./OrderDetails";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const buyer = { id: 1, displayName: "Ona" };
const seller = { id: 2, displayName: "Geronimo" };

const pendingOrder = {
  id: 7,
  artworkListingId: 3,
  artworkTitle: "Sunset over Vilnius",
  artworkImageUrl: null,
  artworkCategory: "Painting",
  price: 120,
  buyerId: buyer.id,
  buyerDisplayName: buyer.displayName,
  buyerCity: "Vilnius",
  sellerId: seller.id,
  sellerDisplayName: seller.displayName,
  sellerCity: "Kaunas",
  status: "Pending",
  pickupNotes: null,
  cancellationReason: null,
  createdAtUtc: "2026-11-20T10:00:00Z",
  handedOverAtUtc: null,
  completedAtUtc: null,
  cancelledAtUtc: null,
};

const orderAt = {
  Pending: pendingOrder,
  HandedOver: {
    ...pendingOrder,
    status: "HandedOver",
    handedOverAtUtc: "2026-11-21T10:00:00Z",
  },
  Completed: {
    ...pendingOrder,
    status: "Completed",
    handedOverAtUtc: "2026-11-21T10:00:00Z",
    completedAtUtc: "2026-11-22T10:00:00Z",
  },
  Cancelled: {
    ...pendingOrder,
    status: "Cancelled",
    cancellationReason: "Changed my mind",
    cancelledAtUtc: "2026-11-21T10:00:00Z",
  },
};

const actionButtons = ["Confirm handover", "Confirm receipt", "Cancel order"];

// What each side should see at every stage of the same order.
const stages = [
  {
    status: "Pending",
    label: "Pending",
    buyer: {
      title: "Waiting for the seller",
      text: "The seller hands over the artwork and confirms the handover.",
      buttons: ["Cancel order"],
    },
    seller: {
      title: "Waiting for you",
      text: "Hand over the artwork to the buyer, then confirm the handover.",
      buttons: ["Confirm handover", "Cancel order"],
    },
  },
  {
    status: "HandedOver",
    label: "Handed over",
    buyer: {
      title: "Waiting for you",
      text: "Confirm that you received the artwork.",
      buttons: ["Confirm receipt"],
    },
    seller: {
      title: "Waiting for the buyer",
      text: "The buyer confirms that they received the artwork.",
      buttons: [],
    },
  },
  {
    status: "Completed",
    label: "Completed",
    buyer: {
      title: "No action needed",
      text: "The order is completed.",
      buttons: [],
    },
    seller: {
      title: "No action needed",
      text: "The order is completed.",
      buttons: [],
    },
  },
  {
    status: "Cancelled",
    label: "Cancelled",
    buyer: {
      title: "No action needed",
      text: "The order was cancelled.",
      buttons: [],
    },
    seller: {
      title: "No action needed",
      text: "The order was cancelled.",
      buttons: [],
    },
  },
];

function signIn(user) {
  useAuth.mockReturnValue({ user, isLoading: false });
}

// Answers the order request with `order`, the dispute request with 404 (no
// problem reported) and the seller reviews request (made by the review form)
// with an empty list.
function mockOrderApi(order) {
  global.fetch = jest.fn((url) => {
    if (url === `/api/orders/${order.id}`) return jsonResponse(order);
    if (url === `/api/orders/${order.id}/dispute`) {
      return jsonResponse({ message: "No dispute." }, 404);
    }
    return jsonResponse({ reviews: [] });
  });
}

function renderOrder() {
  return render(
    <MemoryRouter initialEntries={["/orders/7"]}>
      <Routes>
        <Route path="/orders/:id" element={<OrderDetails />} />
      </Routes>
    </MemoryRouter>
  );
}

// The status badge, which starts with a "Status:" label for screen readers.
function statusBadge() {
  return screen.getByText("Status:", { exact: false }).parentElement;
}

async function openOrderAs(user, order) {
  signIn(user);
  mockOrderApi(order);
  renderOrder();
  return screen.findByRole("region", { name: "Next step" });
}

describe("order summary", () => {
  it.each([
    ["buyer", buyer],
    ["seller", seller],
  ])(
    "shows the artwork title, order number and status to the %s",
    async (_role, user) => {
      await openOrderAs(user, pendingOrder);

      expect(
        screen.getByRole("heading", { level: 1, name: "Sunset over Vilnius" })
      ).toBeInTheDocument();
      expect(
        screen.getByRole("link", { name: "Sunset over Vilnius" })
      ).toHaveAttribute("href", "/listings/3");
      expect(screen.getByText("Order #7")).toBeInTheDocument();
      expect(statusBadge()).toHaveTextContent("Status: Pending");
    }
  );

  it.each([
    ["buyer", buyer, "Seller", "Geronimo", "/users/2"],
    ["seller", seller, "Buyer", "Ona", "/users/1"],
  ])(
    "shows the %s their own role and the other party",
    async (role, user, otherLabel, otherName, otherHref) => {
      await openOrderAs(user, pendingOrder);

      const youAre = screen.getByText("You are the").nextElementSibling;
      expect(youAre).toHaveTextContent(role === "buyer" ? "Buyer" : "Seller");
      expect(screen.getByText(otherLabel)).toBeInTheDocument();
      expect(screen.getByRole("link", { name: otherName })).toHaveAttribute(
        "href",
        otherHref
      );
    }
  );
});

describe.each(stages)("$status order", (stage) => {
  it.each([
    ["buyer", buyer],
    ["seller", seller],
  ])("shows the %s whose action is awaited", async (role, user) => {
    const expected = stage[role];

    const nextStep = await openOrderAs(user, orderAt[stage.status]);

    expect(within(nextStep).getByText(expected.title)).toBeInTheDocument();
    expect(within(nextStep).getByText(expected.text)).toBeInTheDocument();
    expect(statusBadge()).toHaveTextContent(`Status: ${stage.label}`);
  });

  it.each([
    ["buyer", buyer],
    ["seller", seller],
  ])(
    "gives the %s only the actions allowed at this stage",
    async (role, user) => {
      const expected = stage[role];

      await openOrderAs(user, orderAt[stage.status]);

      for (const name of actionButtons) {
        const button = screen.queryByRole("button", { name });
        if (expected.buttons.includes(name)) {
          expect(button).toBeInTheDocument();
        } else {
          expect(button).not.toBeInTheDocument();
        }
      }
    }
  );
});

describe("next step after an action", () => {
  it("moves the order to the buyer after the seller confirms handover", async () => {
    const user = userEvent.setup();
    signIn(seller);
    global.fetch = jest.fn((url, options) => {
      if (url.endsWith("/dispute")) {
        return jsonResponse({ message: "No dispute." }, 404);
      }
      return options?.method === "POST"
        ? jsonResponse(orderAt.HandedOver)
        : jsonResponse(pendingOrder);
    });
    renderOrder();

    await user.click(
      await screen.findByRole("button", { name: "Confirm handover" })
    );

    const nextStep = await screen.findByRole("region", { name: "Next step" });
    expect(
      await within(nextStep).findByText("Waiting for the buyer")
    ).toBeInTheDocument();
    expect(statusBadge()).toHaveTextContent("Status: Handed over");
    const [url, options] = global.fetch.mock.calls.find(
      ([, requestOptions]) => requestOptions?.method === "POST"
    );
    expect(url).toBe("/api/orders/7/handover");
    expect(options.method).toBe("POST");
  });
});

describe("accessing an order", () => {
  it("waits for session restoration before loading an order", () => {
    useAuth.mockReturnValue({ user: null, isLoading: true });
    global.fetch = jest.fn();
    renderOrder();
    expect(screen.getByRole("status")).toHaveTextContent(
      "Checking your session"
    );
    expect(global.fetch).not.toHaveBeenCalled();
  });

  it("directs visitors to login without fetching private order data", () => {
    signIn(null);
    global.fetch = jest.fn();
    renderOrder();
    expect(screen.getByRole("link", { name: "Log in" })).toHaveAttribute(
      "href",
      "/login"
    );
    expect(global.fetch).not.toHaveBeenCalled();
  });

  it.each([
    [403, /only view orders where you are the buyer or the seller/],
    [404, /order does not exist/],
  ])("explains a %i and links back to orders", async (status, message) => {
    signIn(buyer);
    global.fetch = jest.fn(() => jsonResponse({}, status));
    renderOrder();
    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Back to my orders" })
    ).toHaveAttribute("href", "/orders");
  });

  it("reloads the order after a temporary failure", async () => {
    const user = userEvent.setup();
    signIn(buyer);
    mockOrderApi(pendingOrder);
    global.fetch.mockImplementationOnce(() => jsonResponse({}, 500));
    renderOrder();
    await user.click(await screen.findByText("Try again"));
    expect(await screen.findByText("Order #7")).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });
});

describe("failed handover", () => {
  it.each([
    [403, {}, /not allowed/],
    [409, { message: "Already cancelled" }, /Already cancelled/],
    [500, null, /Something went wrong/],
  ])(
    "keeps the order pending after a %i and lets the seller retry",
    async (status, body, message) => {
      const user = userEvent.setup();
      await openOrderAs(seller, pendingOrder);
      global.fetch.mockImplementationOnce(() => jsonResponse(body, status));
      await user.click(screen.getByText("Confirm handover"));
      expect(await screen.findByRole("alert")).toHaveTextContent(message);
      expect(statusBadge()).toHaveTextContent("Pending");
      global.fetch.mockImplementationOnce(() =>
        jsonResponse(orderAt.HandedOver)
      );
      await user.click(screen.getByText("Confirm handover"));
      expect(await screen.findByText(/Handover confirmed/)).toBeInTheDocument();
      expect(statusBadge()).toHaveTextContent("Handed over");
      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    }
  );
});
