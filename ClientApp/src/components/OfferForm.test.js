import React from "react";
import { render, screen, fireEvent } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import OfferForm from "./OfferForm";
import { jsonResponse } from "../testUtils";

beforeEach(() => {
  global.fetch = jest.fn();
  render(
    <MemoryRouter>
      <OfferForm listingId={5} />
    </MemoryRouter>
  );
  fireEvent.click(screen.getByText("Make an offer"));
});
function submitOffer(amount, message = "") {
  fireEvent.change(screen.getByRole("spinbutton"), {
    target: { value: amount },
  });
  fireEvent.change(screen.getByRole("textbox"), { target: { value: message } });
  fireEvent.click(screen.getByText("Send offer"));
}

it.each(["", "0", "-1", "1000000.01", "12.345"])(
  "rejects amount '%s' before sending anything",
  (amount) => {
    submitOffer(amount);
    expect(screen.getByRole("alert")).toHaveTextContent(
      "at most two decimal places"
    );
    expect(global.fetch).not.toHaveBeenCalled();
  }
);
it.each([
  ["0.01", "  ", null],
  ["1000000", " Today? ", "Today?"],
])(
  "accepts boundary amount %s and normalizes the message",
  async (amount, input, message) => {
    global.fetch.mockImplementationOnce(() => jsonResponse({}, 201));
    submitOffer(amount, input);
    expect(await screen.findByText("Offer submitted.")).toBeInTheDocument();
    expect(screen.queryByText("Make an offer")).not.toBeInTheDocument();
    const [url, request] = global.fetch.mock.calls[0];
    expect(url).toBe("/api/offers");
    expect(request.method).toBe("POST");
    expect(JSON.parse(request.body)).toEqual({
      artworkListingId: 5,
      amount: Number(amount),
      message,
    });
  }
);
it.each(["Cancel", "Make an offer"])(
  "closes with %s and resets the error",
  (button) => {
    submitOffer("0");
    fireEvent.click(screen.getByText(button));
    const trigger = screen.getByText("Make an offer");
    expect(trigger).toHaveFocus();
    expect(trigger).toHaveAttribute("aria-expanded", "false");
    fireEvent.click(trigger);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  }
);
it.each([
  [401, {}, "session has expired"],
  [409, { message: "Listing sold" }, "Listing sold"],
  [400, { errors: { amount: ["Too low"] } }, "Too low"],
  [500, null, "Unable to send your offer"],
])(
  "handles a %i response without losing the offer",
  async (status, body, message) => {
    global.fetch.mockImplementationOnce(() => jsonResponse(body, status));
    submitOffer("42", "Can collect");
    expect(await screen.findByRole("alert")).toHaveTextContent(message);
    expect(screen.getByRole("spinbutton")).toHaveValue(42);
    expect(screen.getByRole("textbox")).toHaveValue("Can collect");
  }
);
it("prevents a second submission while waiting", () => {
  global.fetch.mockImplementationOnce(() => new Promise(() => {}));
  submitOffer("12");
  expect(screen.getByText("Sending offer...")).toBeDisabled();
  fireEvent.submit(screen.getByRole("spinbutton").form);
  expect(global.fetch).toHaveBeenCalledTimes(1);
});

it("allows retry when the connection fails", async () => {
  global.fetch.mockRejectedValueOnce(new Error("offline"));
  submitOffer("12");
  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Unable to connect"
  );
  expect(screen.getByText("Send offer")).toBeEnabled();
});
