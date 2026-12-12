import React from "react";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import MyOrders from "./MyOrders";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const ona = { id: 1, displayName: "Ona" };

const purchase = {
  id: 7,
  artworkTitle: "Sunset over Vilnius",
  price: 120,
  status: "HandedOver",
  buyerDisplayName: "Ona",
  buyerCity: "Vilnius",
  sellerDisplayName: "Geronimo",
  sellerCity: "Kaunas",
  createdAtUtc: "2026-11-20T10:00:00Z",
};

const sale = {
  ...purchase,
  id: 8,
  artworkTitle: "Morning fog",
  price: 80,
  status: "Pending",
  buyerDisplayName: "Rasa",
  buyerCity: "Klaipėda",
  sellerDisplayName: "Ona",
  sellerCity: "Vilnius",
};

function signIn(currentUser) {
  useAuth.mockReturnValue({ user: currentUser, isLoading: false });
}

// Answers each role with its own list, so switching tabs shows other orders.
function mockOrders({ buyer = [purchase], seller = [sale] } = {}) {
  global.fetch = jest.fn((url) =>
    jsonResponse(url.endsWith("role=seller") ? seller : buyer)
  );
}

function renderPage() {
  return render(
    <MemoryRouter>
      <MyOrders />
    </MemoryRouter>
  );
}

function items() {
  return screen.getAllByRole("listitem");
}

it("asks visitors to log in and loads nothing", () => {
  signIn(null);
  global.fetch = jest.fn();

  renderPage();

  expect(
    screen.getByText("Log in to see your purchases and sales.")
  ).toBeInTheDocument();
  expect(global.fetch).not.toHaveBeenCalled();
});

it("shows purchases first with the seller, price and status", async () => {
  signIn(ona);
  mockOrders();

  renderPage();

  const link = await screen.findByRole("link", {
    name: "Sunset over Vilnius",
  });
  expect(global.fetch).toHaveBeenCalledWith(
    "/api/orders?role=buyer",
    expect.anything()
  );
  expect(screen.getByRole("tab", { name: "Purchases" })).toHaveAttribute(
    "aria-selected",
    "true"
  );
  expect(link).toHaveAttribute("href", "/orders/7");

  const [order] = items();
  expect(
    within(order).getByText("Seller: Geronimo, Kaunas", { exact: false })
  ).toBeInTheDocument();
  expect(within(order).getByText(/120,00/)).toBeInTheDocument();
  expect(within(order).getByText("Handed over")).toBeInTheDocument();
});

it("shows sales with the buyer when the Sales tab is chosen", async () => {
  const user = userEvent.setup();
  signIn(ona);
  mockOrders();
  renderPage();
  await screen.findByRole("link", { name: "Sunset over Vilnius" });

  await user.click(screen.getByRole("tab", { name: "Sales" }));

  const link = await screen.findByRole("link", { name: "Morning fog" });
  expect(global.fetch).toHaveBeenLastCalledWith(
    "/api/orders?role=seller",
    expect.anything()
  );
  expect(screen.getByRole("tab", { name: "Sales" })).toHaveAttribute(
    "aria-selected",
    "true"
  );
  expect(link).toHaveAttribute("href", "/orders/8");
  const [order] = items();
  expect(
    within(order).getByText("Buyer: Rasa, Klaipėda", { exact: false })
  ).toBeInTheDocument();
  expect(within(order).getByText("Pending")).toBeInTheDocument();
  expect(
    screen.queryByRole("link", { name: "Sunset over Vilnius" })
  ).not.toBeInTheDocument();
});

it("suggests exploring art when there are no purchases", async () => {
  signIn(ona);
  mockOrders({ buyer: [] });

  renderPage();

  expect(
    await screen.findByText("You have not bought anything yet.", {
      exact: false,
    })
  ).toBeInTheDocument();
  expect(screen.getByRole("link", { name: "Explore art" })).toHaveAttribute(
    "href",
    "/artworklistings"
  );
});

it("says when no one has ordered the user's artwork yet", async () => {
  const user = userEvent.setup();
  signIn(ona);
  mockOrders({ seller: [] });
  renderPage();
  await screen.findByRole("link", { name: "Sunset over Vilnius" });

  await user.click(screen.getByRole("tab", { name: "Sales" }));

  expect(
    await screen.findByText("No one has ordered your artwork yet.")
  ).toBeInTheDocument();
});

it("lets the user try loading again after an error", async () => {
  const user = userEvent.setup();
  signIn(ona);
  let loads = 0;
  global.fetch = jest.fn(() => {
    loads += 1;
    return loads === 1
      ? jsonResponse({ message: "Server error." }, 500)
      : jsonResponse([purchase]);
  });
  renderPage();

  expect(
    await screen.findByText("Unable to load your orders.")
  ).toBeInTheDocument();
  await user.click(screen.getByRole("button", { name: "Try again" }));

  expect(
    await screen.findByRole("link", { name: "Sunset over Vilnius" })
  ).toBeInTheDocument();
});
