import React from "react";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import OrderDispute from "./OrderDispute";
import { jsonResponse } from "../testUtils";

const buyerId = 1;
const sellerId = 2;
const order = { id: 7, status: "Pending" };

const openDispute = {
  id: 3,
  orderId: 7,
  reporterId: buyerId,
  reporterDisplayName: "Ona",
  reason: "The seller did not show up.",
  status: "Open",
  resolution: null,
  resolvedByAdminId: null,
  resolvedByAdminDisplayName: null,
  createdAtUtc: "2026-12-01T10:00:00Z",
  resolvedAtUtc: null,
};

const resolvedDispute = {
  ...openDispute,
  status: "Resolved",
  resolution: "Buyer and seller agreed on a new pickup date.",
  resolvedByAdminId: 9,
  resolvedByAdminDisplayName: "Admin",
  resolvedAtUtc: "2026-12-02T10:00:00Z",
};

const noDispute = () => jsonResponse({ message: "No dispute." }, 404);

function renderDispute(currentUserId, orderToShow = order) {
  return render(
    <OrderDispute order={orderToShow} currentUserId={currentUserId} />
  );
}

function section() {
  return screen.findByRole("region", { name: "Problem with this order" });
}

function postCalls() {
  return global.fetch.mock.calls.filter(
    ([, options]) => options?.method === "POST"
  );
}

describe("before a problem is reported", () => {
  it.each([
    ["buyer", buyerId],
    ["seller", sellerId],
  ])("lets the %s report a problem", async (_role, userId) => {
    global.fetch = jest.fn(noDispute);

    renderDispute(userId);

    expect(
      await screen.findByRole("button", { name: "Report a problem" })
    ).toBeInTheDocument();
    expect(global.fetch).toHaveBeenCalledWith(
      "/api/orders/7/dispute",
      expect.anything()
    );
  });

  it("shows nothing on a cancelled order without a dispute", async () => {
    global.fetch = jest.fn(noDispute);

    const { container } = renderDispute(buyerId, {
      ...order,
      status: "Cancelled",
    });

    await waitFor(() => expect(global.fetch).toHaveBeenCalled());
    expect(container).toBeEmptyDOMElement();
  });
});

describe("report submission", () => {
  it("sends the trimmed reason and shows the report waiting for an admin", async () => {
    const user = userEvent.setup();
    global.fetch = jest.fn((url, options) =>
      options?.method === "POST" ? jsonResponse(openDispute, 201) : noDispute()
    );
    renderDispute(buyerId);

    await user.click(
      await screen.findByRole("button", { name: "Report a problem" })
    );
    const send = screen.getByRole("button", { name: "Send report" });
    expect(send).toBeDisabled();

    await user.type(
      screen.getByLabelText("What went wrong?"),
      "  The seller did not show up.  "
    );
    expect(send).toBeEnabled();
    await user.click(send);

    const [[url, options]] = postCalls();
    expect(url).toBe("/api/orders/7/dispute");
    expect(JSON.parse(options.body)).toEqual({
      reason: "The seller did not show up.",
    });

    expect(
      await screen.findByText("Your report was sent. An admin will review it.")
    ).toBeInTheDocument();
    expect(
      screen.getByText("You reported a problem", { exact: false })
    ).toBeInTheDocument();
    expect(
      screen.getByText("Waiting for an admin to review it.")
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Report a problem" })
    ).not.toBeInTheDocument();
  });

  it("closes the form without sending when the user cancels", async () => {
    const user = userEvent.setup();
    global.fetch = jest.fn(noDispute);
    renderDispute(buyerId);

    await user.click(
      await screen.findByRole("button", { name: "Report a problem" })
    );
    await user.click(screen.getByRole("button", { name: "Cancel" }));

    expect(screen.queryByLabelText("What went wrong?")).not.toBeInTheDocument();
    expect(postCalls()).toHaveLength(0);
  });

  it("keeps the form and shows the server message when the report is rejected", async () => {
    const user = userEvent.setup();
    global.fetch = jest.fn((url, options) =>
      options?.method === "POST"
        ? jsonResponse(
            { message: "Problems cannot be reported for cancelled orders." },
            400
          )
        : noDispute()
    );
    renderDispute(buyerId);

    await user.click(
      await screen.findByRole("button", { name: "Report a problem" })
    );
    await user.type(screen.getByLabelText("What went wrong?"), "Broken frame");
    await user.click(screen.getByRole("button", { name: "Send report" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Problems cannot be reported for cancelled orders."
    );
    expect(screen.getByLabelText("What went wrong?")).toHaveValue(
      "Broken frame"
    );
  });

  it("shows a connection error when the server cannot be reached", async () => {
    const user = userEvent.setup();
    global.fetch = jest.fn((url, options) =>
      options?.method === "POST"
        ? Promise.reject(new Error("Network down"))
        : noDispute()
    );
    renderDispute(buyerId);

    await user.click(
      await screen.findByRole("button", { name: "Report a problem" })
    );
    await user.type(screen.getByLabelText("What went wrong?"), "Broken frame");
    await user.click(screen.getByRole("button", { name: "Send report" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Unable to connect to the server. Please try again."
    );
  });
});

describe("409 conflict", () => {
  it("shows the server message and loads the report the other side sent first", async () => {
    const user = userEvent.setup();
    let disputeLoads = 0;
    global.fetch = jest.fn((url, options) => {
      if (options?.method === "POST") {
        return jsonResponse(
          { message: "A dispute has already been opened for this order." },
          409
        );
      }
      disputeLoads += 1;
      // The first load finds nothing; after the conflict the seller's report is there.
      return disputeLoads === 1
        ? noDispute()
        : jsonResponse({
            ...openDispute,
            reporterId: sellerId,
            reporterDisplayName: "Geronimo",
            reason: "The buyer did not come.",
          });
    });
    renderDispute(buyerId);

    await user.click(
      await screen.findByRole("button", { name: "Report a problem" })
    );
    await user.type(screen.getByLabelText("What went wrong?"), "Late");
    await user.click(screen.getByRole("button", { name: "Send report" }));

    expect(
      await screen.findByText("Geronimo reported a problem", { exact: false })
    ).toBeInTheDocument();
    expect(screen.getByText("The buyer did not come.")).toBeInTheDocument();
    expect(screen.getByRole("alert")).toHaveTextContent(
      "A dispute has already been opened for this order."
    );
    expect(screen.queryByLabelText("What went wrong?")).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Report a problem" })
    ).not.toBeInTheDocument();
  });
});

describe("open dispute", () => {
  it("shows the other side who reported the problem and why", async () => {
    global.fetch = jest.fn(() => jsonResponse(openDispute));

    renderDispute(sellerId);

    const dispute = await section();
    expect(
      within(dispute).getByText("Ona reported a problem", { exact: false })
    ).toBeInTheDocument();
    expect(
      within(dispute).getByText("The seller did not show up.")
    ).toBeInTheDocument();
    expect(
      within(dispute).getByText("Waiting for an admin to review it.")
    ).toBeInTheDocument();
    expect(
      within(dispute).queryByRole("button", { name: "Report a problem" })
    ).not.toBeInTheDocument();
  });
});

describe("admin decision", () => {
  it.each([
    ["buyer", buyerId, "You reported a problem"],
    ["seller", sellerId, "Ona reported a problem"],
  ])("is shown to the %s", async (_role, userId, reportedBy) => {
    global.fetch = jest.fn(() => jsonResponse(resolvedDispute));

    renderDispute(userId);

    const dispute = await section();
    expect(
      within(dispute).getByText(reportedBy, { exact: false })
    ).toBeInTheDocument();
    expect(within(dispute).getByText("Admin decision")).toBeInTheDocument();
    expect(
      within(dispute).getByText("Buyer and seller agreed on a new pickup date.")
    ).toBeInTheDocument();
    expect(
      within(dispute).getByText("Resolved on", { exact: false })
    ).toBeInTheDocument();
    expect(
      within(dispute).queryByText("Waiting for an admin to review it.")
    ).not.toBeInTheDocument();
  });

  it("is still shown after the order is cancelled", async () => {
    global.fetch = jest.fn(() => jsonResponse(resolvedDispute));

    renderDispute(buyerId, { ...order, status: "Cancelled" });

    expect(await screen.findByText("Admin decision")).toBeInTheDocument();
  });
});

describe("loading errors", () => {
  it("lets the user try loading the dispute again", async () => {
    const user = userEvent.setup();
    let loads = 0;
    global.fetch = jest.fn(() => {
      loads += 1;
      return loads === 1
        ? jsonResponse({ message: "Server error." }, 500)
        : jsonResponse(openDispute);
    });
    renderDispute(buyerId);

    expect(
      await screen.findByText("Unable to load the problem report.")
    ).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Try again" }));

    expect(
      await screen.findByText("You reported a problem", { exact: false })
    ).toBeInTheDocument();
  });
});
