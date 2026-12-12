import React from "react";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import AdminDisputes from "./AdminDisputes";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const admin = { id: 9, displayName: "Admin", isAdmin: true };

const openDispute = {
  id: 3,
  orderId: 7,
  artworkTitle: "Sunset over Vilnius",
  buyerId: 1,
  sellerId: 2,
  reporterId: 1,
  reporterDisplayName: "Ona",
  reason: "The seller did not show up.",
  status: "Open",
  resolution: null,
  resolvedByAdminId: null,
  resolvedByAdminDisplayName: null,
  createdAtUtc: "2026-12-01T10:00:00Z",
  resolvedAtUtc: null,
};

const otherOpenDispute = {
  ...openDispute,
  id: 4,
  orderId: 8,
  artworkTitle: "Morning fog",
  reporterId: 2,
  reporterDisplayName: "Geronimo",
  reason: "The buyer did not come.",
};

const resolvedDispute = {
  ...openDispute,
  status: "Resolved",
  resolution: "Buyer and seller agreed on a new pickup date.",
  resolvedByAdminId: admin.id,
  resolvedByAdminDisplayName: "Admin",
  resolvedAtUtc: "2026-12-02T10:00:00Z",
};

function signIn(user) {
  useAuth.mockReturnValue({ user, isLoading: false });
}

function renderPage() {
  return render(
    <MemoryRouter>
      <AdminDisputes />
    </MemoryRouter>
  );
}

function card(orderId) {
  return screen.findByRole("article", {
    name: `Dispute for order #${orderId}`,
  });
}

function postCalls() {
  return global.fetch.mock.calls.filter(
    ([, options]) => options?.method === "POST"
  );
}

// Answers list requests with `disputes` and resolve requests with `resolveResponse`.
function mockApi(disputes, resolveResponse) {
  global.fetch = jest.fn((url, options) =>
    options?.method === "POST" ? resolveResponse() : jsonResponse(disputes)
  );
}

describe("access", () => {
  it("asks visitors to log in and loads nothing", () => {
    signIn(null);
    global.fetch = jest.fn();

    renderPage();

    expect(screen.getByText("Log in to see this page.")).toBeInTheDocument();
    expect(global.fetch).not.toHaveBeenCalled();
  });

  it("tells users who are not admins that the page is only for admins", () => {
    signIn({ id: 1, displayName: "Ona", isAdmin: false });
    global.fetch = jest.fn();

    renderPage();

    expect(
      screen.getByText("This page is only for admins.")
    ).toBeInTheDocument();
    expect(global.fetch).not.toHaveBeenCalled();
  });

  it("treats a 403 from the server as not being an admin", async () => {
    signIn(admin);
    global.fetch = jest.fn(() =>
      jsonResponse({ message: "Admins only." }, 403)
    );

    renderPage();

    expect(
      await screen.findByText("This page is only for admins.")
    ).toBeInTheDocument();
  });
});

describe("list", () => {
  it("shows open disputes first with who reported them and why", async () => {
    signIn(admin);
    mockApi([openDispute]);

    renderPage();

    const dispute = await card(7);
    expect(global.fetch).toHaveBeenCalledWith(
      "/api/disputes?status=Open",
      expect.anything()
    );
    expect(
      within(dispute).getByRole("heading", {
        name: "Order #7: Sunset over Vilnius",
      })
    ).toBeInTheDocument();
    expect(within(dispute).getByText("Open")).toBeInTheDocument();
    expect(
      within(dispute).getByText("Reported by Ona (buyer) on", { exact: false })
    ).toBeInTheDocument();
    expect(
      within(dispute).getByText("The seller did not show up.")
    ).toBeInTheDocument();
    expect(
      within(dispute).getByRole("link", { name: "Buyer" })
    ).toHaveAttribute("href", "/users/1");
    expect(
      within(dispute).getByRole("link", { name: "Seller" })
    ).toHaveAttribute("href", "/users/2");
  });

  it("shows when the seller reported the problem", async () => {
    signIn(admin);
    mockApi([otherOpenDispute]);

    renderPage();

    expect(
      within(await card(8)).getByText("Reported by Geronimo (seller) on", {
        exact: false,
      })
    ).toBeInTheDocument();
  });

  it.each([
    ["Resolved", "/api/disputes?status=Resolved"],
    ["All", "/api/disputes"],
  ])("loads %s disputes when that filter is chosen", async (label, url) => {
    const user = userEvent.setup();
    signIn(admin);
    mockApi([]);
    renderPage();
    await screen.findByText("There are no open disputes.");

    await user.click(screen.getByRole("button", { name: label }));

    expect(global.fetch).toHaveBeenLastCalledWith(url, expect.anything());
    expect(screen.getByRole("button", { name: label })).toHaveAttribute(
      "aria-pressed",
      "true"
    );
    expect(
      await screen.findByText("There are no disputes here.")
    ).toBeInTheDocument();
  });

  it("shows the decision of a resolved dispute without a form", async () => {
    signIn(admin);
    mockApi([resolvedDispute]);

    renderPage();

    const dispute = await card(7);
    expect(within(dispute).getByText("Resolved")).toBeInTheDocument();
    expect(within(dispute).getByText("Decision")).toBeInTheDocument();
    expect(
      within(dispute).getByText("Buyer and seller agreed on a new pickup date.")
    ).toBeInTheDocument();
    expect(
      within(dispute).getByText("Resolved by Admin on", { exact: false })
    ).toBeInTheDocument();
    expect(
      within(dispute).queryByRole("button", { name: "Resolve dispute" })
    ).not.toBeInTheDocument();
  });

  it("lets the admin try loading again after an error", async () => {
    const user = userEvent.setup();
    signIn(admin);
    let loads = 0;
    global.fetch = jest.fn(() => {
      loads += 1;
      return loads === 1
        ? jsonResponse({ message: "Server error." }, 500)
        : jsonResponse([openDispute]);
    });
    renderPage();

    expect(
      await screen.findByText("Unable to load disputes.")
    ).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Try again" }));

    expect(await card(7)).toBeInTheDocument();
  });
});

describe("resolving", () => {
  it("sends the trimmed decision and removes the dispute from the Open list", async () => {
    const user = userEvent.setup();
    signIn(admin);
    mockApi([openDispute, otherOpenDispute], () =>
      jsonResponse(resolvedDispute)
    );
    renderPage();

    const dispute = await card(7);
    const resolve = within(dispute).getByRole("button", {
      name: "Resolve dispute",
    });
    expect(resolve).toBeDisabled();

    await user.type(
      within(dispute).getByLabelText("Decision"),
      "  Buyer and seller agreed on a new pickup date.  "
    );
    await user.click(resolve);

    const [[url, options]] = postCalls();
    expect(url).toBe("/api/disputes/3/resolve");
    expect(JSON.parse(options.body)).toEqual({
      resolution: "Buyer and seller agreed on a new pickup date.",
    });
    expect(
      await screen.findByText("The dispute for order #7 was resolved.")
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("article", { name: "Dispute for order #7" })
    ).not.toBeInTheDocument();
    expect(await card(8)).toBeInTheDocument();
  });

  it("updates the dispute in place under the All filter", async () => {
    const user = userEvent.setup();
    signIn(admin);
    mockApi([openDispute], () => jsonResponse(resolvedDispute));
    renderPage();
    await card(7);
    await user.click(screen.getByRole("button", { name: "All" }));

    const dispute = await card(7);
    await user.type(within(dispute).getByLabelText("Decision"), "Agreed");
    await user.click(
      within(dispute).getByRole("button", { name: "Resolve dispute" })
    );

    expect(
      await within(dispute).findByText(
        "Buyer and seller agreed on a new pickup date."
      )
    ).toBeInTheDocument();
    expect(within(dispute).getByText("Resolved")).toBeInTheDocument();
    expect(
      screen.getByText("The dispute for order #7 was resolved.")
    ).toBeInTheDocument();
  });

  it("does not let an admin resolve a dispute on their own order", async () => {
    signIn({ ...admin, id: openDispute.sellerId });
    mockApi([openDispute]);

    renderPage();

    const dispute = await card(7);
    expect(
      within(dispute).getByText(/another admin has to resolve it/)
    ).toBeInTheDocument();
    expect(
      within(dispute).queryByRole("button", { name: "Resolve dispute" })
    ).not.toBeInTheDocument();
  });

  it("explains a 409 conflict and reloads the list", async () => {
    const user = userEvent.setup();
    signIn(admin);
    let loads = 0;
    global.fetch = jest.fn((url, options) => {
      if (options?.method === "POST") {
        return jsonResponse(
          { message: "This dispute has already been resolved." },
          409
        );
      }
      loads += 1;
      // Another admin resolves it between the first and the second load.
      return jsonResponse(loads === 1 ? [openDispute] : []);
    });
    renderPage();

    const dispute = await card(7);
    await user.type(within(dispute).getByLabelText("Decision"), "Agreed");
    await user.click(
      within(dispute).getByRole("button", { name: "Resolve dispute" })
    );

    expect(
      await screen.findByText(
        "Another admin already resolved the dispute for order #7. The list was refreshed."
      )
    ).toBeInTheDocument();
    expect(
      await screen.findByText("There are no open disputes.")
    ).toBeInTheDocument();
    expect(loads).toBe(2);
  });

  it("shows the server message when the decision is rejected", async () => {
    const user = userEvent.setup();
    signIn(admin);
    mockApi([openDispute], () =>
      jsonResponse({ message: "Resolution is required." }, 400)
    );
    renderPage();

    const dispute = await card(7);
    await user.type(within(dispute).getByLabelText("Decision"), "x");
    await user.click(
      within(dispute).getByRole("button", { name: "Resolve dispute" })
    );

    expect(await within(dispute).findByRole("alert")).toHaveTextContent(
      "Resolution is required."
    );
    expect(within(dispute).getByLabelText("Decision")).toHaveValue("x");
  });
});
