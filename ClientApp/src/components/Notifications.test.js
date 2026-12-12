import React from "react";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import Notifications, { NotificationsNavItem } from "./Notifications";
import { NotificationsProvider } from "../NotificationsContext";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const originalFetch = global.fetch;
let items;

function notification(id, overrides = {}) {
  return {
    id,
    message: `Notification ${id}`,
    link: null,
    createdAtUtc: "2026-12-01T10:00:00Z",
    readAtUtc: null,
    ...overrides,
  };
}

// Mock HTTP only: components, API helper, polling and context remain real.
function respond(path, options = {}) {
  if (options.method === "PATCH") {
    const id = Number(path.split("/")[3]);
    items = items.map((item) =>
      path.endsWith("/read-all") || item.id === id
        ? { ...item, readAtUtc: "2026-12-02T10:00:00Z" }
        : item
    );
    return jsonResponse(undefined, 204);
  }
  if (path.endsWith("/unread-count")) {
    return jsonResponse({
      unreadCount: items.filter((item) => item.readAtUtc === null).length,
    });
  }
  if (path.startsWith("/api/notifications?")) {
    const page = Number(
      new URL(path, "http://localhost").searchParams.get("page")
    );
    return jsonResponse({
      items: items.slice((page - 1) * 20, page * 20),
      totalCount: items.length,
    });
  }
  throw new Error(`Unexpected request: ${path}`);
}

function renderNotifications() {
  return render(
    <MemoryRouter initialEntries={["/notifications"]}>
      <NotificationsProvider>
        <ul>
          <NotificationsNavItem />
        </ul>
        <Routes>
          <Route path="/notifications" element={<Notifications />} />
          <Route path="/orders/:id" element={<p>Order details</p>} />
          <Route path="/offers" element={<p>Offers page</p>} />
          <Route path="/login" element={<p>Login page</p>} />
        </Routes>
      </NotificationsProvider>
    </MemoryRouter>
  );
}

beforeEach(() => {
  jest.clearAllMocks();
  useAuth.mockReturnValue({ user: { id: 1 }, isLoading: false });
  items = [notification(1)];
  global.fetch = jest.fn(respond);
});

afterEach(() => {
  global.fetch = originalFetch;
});

it("waits for authentication without requesting notifications", () => {
  useAuth.mockReturnValue({ user: null, isLoading: true });
  renderNotifications();
  expect(screen.getByRole("status")).toHaveTextContent("Checking your session");
  expect(global.fetch).not.toHaveBeenCalled();
});

it("asks guests to log in and hides the notification navigation", async () => {
  const user = userEvent.setup();
  useAuth.mockReturnValue({ user: null, isLoading: false });
  renderNotifications();
  expect(
    screen.queryByRole("link", { name: "Notifications" })
  ).not.toBeInTheDocument();
  await user.click(screen.getByRole("link", { name: "Log in" }));
  expect(screen.getByText("Login page")).toBeInTheDocument();
  expect(global.fetch).not.toHaveBeenCalled();
});

it("shows loading followed by an empty list", async () => {
  items = [];
  renderNotifications();
  expect(screen.getByRole("status")).toHaveTextContent("Loading notifications");
  expect(await screen.findByText("No notifications yet.")).toBeInTheDocument();
  expect(
    screen.getByRole("button", { name: "Mark all as read" })
  ).toBeDisabled();
});

it("marks one notification read and refreshes the list and unread count", async () => {
  const user = userEvent.setup();
  renderNotifications();
  await screen.findByRole("link", { name: "Notifications, 1 unread" });
  await user.click(await screen.findByRole("button", { name: "Mark as read" }));
  await waitFor(() =>
    expect(screen.queryByText("Unread")).not.toBeInTheDocument()
  );
  expect(
    await screen.findByRole("link", { name: "Notifications" })
  ).toBeInTheDocument();
  expect(global.fetch).toHaveBeenCalledWith(
    "/api/notifications/1/read",
    expect.objectContaining({ method: "PATCH" })
  );
});

it("marks all notifications read and clears the badge", async () => {
  const user = userEvent.setup();
  items = [notification(1), notification(2)];
  renderNotifications();
  await screen.findByRole("link", { name: "Notifications, 2 unread" });
  await screen.findByText("Notification 2");
  await user.click(screen.getByRole("button", { name: "Mark all as read" }));
  await waitFor(() => expect(screen.queryAllByText("Unread")).toHaveLength(0));
  expect(
    await screen.findByRole("link", { name: "Notifications" })
  ).toBeInTheDocument();
  expect(global.fetch).toHaveBeenCalledWith(
    "/api/notifications/read-all",
    expect.objectContaining({ method: "PATCH" })
  );
});

it.each([
  ["/orders/7", "Order details"],
  ["/offers", "Offers page"],
])("marks a notification read before opening %s", async (link, destination) => {
  const user = userEvent.setup();
  items = [notification(1, { link })];
  renderNotifications();
  await user.click(await screen.findByRole("button", { name: "Open" }));
  expect(await screen.findByText(destination)).toBeInTheDocument();
  expect(items[0].readAtUtc).not.toBeNull();
});

it("does not offer navigation to an external notification link", async () => {
  items = [notification(1, { link: "https://example.com" })];
  renderNotifications();
  expect(
    await screen.findByRole("button", { name: "Mark as read" })
  ).toBeInTheDocument();
  expect(screen.queryByRole("link", { name: "Open" })).not.toBeInTheDocument();
  expect(
    screen.queryByRole("button", { name: "Open" })
  ).not.toBeInTheDocument();
});

it("shows a read notification as a direct link", async () => {
  items = [
    notification(1, { link: "/orders/7", readAtUtc: "2026-12-02T10:00:00Z" }),
  ];
  renderNotifications();
  expect(await screen.findByRole("link", { name: "Open" })).toHaveAttribute(
    "href",
    "/orders/7"
  );
  expect(screen.queryByText("Unread")).not.toBeInTheDocument();
});

it("loads the next page and returns to the previous page", async () => {
  const user = userEvent.setup();
  items = Array.from({ length: 21 }, (_, index) => notification(index + 1));
  renderNotifications();
  await screen.findByText("Notification 1");
  expect(screen.getByRole("button", { name: "Previous" })).toBeDisabled();
  await user.click(screen.getByRole("button", { name: "Next" }));
  expect(await screen.findByText("Notification 21")).toBeInTheDocument();
  expect(screen.queryByText("Notification 1")).not.toBeInTheDocument();
  expect(screen.getByRole("button", { name: "Next" })).toBeDisabled();
  await user.click(screen.getByRole("button", { name: "Previous" }));
  expect(await screen.findByText("Notification 1")).toBeInTheDocument();
});

it("retries a failed list request", async () => {
  const user = userEvent.setup();
  let failed = false;
  global.fetch.mockImplementation((path, options) => {
    if (path.includes("?page=") && !failed) {
      failed = true;
      return jsonResponse({ message: "Cannot load notifications." }, 500);
    }
    return respond(path, options);
  });
  renderNotifications();
  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Cannot load notifications."
  );
  await user.click(screen.getByRole("button", { name: "Try again" }));
  expect(await screen.findByText("Notification 1")).toBeInTheDocument();
  expect(screen.queryByRole("alert")).not.toBeInTheDocument();
});

it("preserves unread state and stays on the page when marking read fails", async () => {
  const user = userEvent.setup();
  items = [notification(1, { link: "/orders/7" })];
  global.fetch.mockImplementation((path, options) =>
    options?.method === "PATCH"
      ? jsonResponse({ message: "Cannot save notification." }, 500)
      : respond(path, options)
  );
  renderNotifications();
  await user.click(await screen.findByRole("button", { name: "Open" }));
  expect(await screen.findByRole("alert")).toHaveTextContent(
    "Cannot save notification."
  );
  expect(screen.getByText("Unread")).toBeInTheDocument();
  expect(screen.getByRole("button", { name: "Open" })).toBeEnabled();
  expect(screen.queryByText("Order details")).not.toBeInTheDocument();
});

it("blocks duplicate updates while a request is pending", async () => {
  const user = userEvent.setup();
  let finish;
  global.fetch.mockImplementation((path, options) =>
    options?.method === "PATCH"
      ? new Promise((resolve) => {
          finish = () => resolve(respond(path, options));
        })
      : respond(path, options)
  );
  renderNotifications();
  await user.click(await screen.findByRole("button", { name: "Mark as read" }));
  const button = screen.getByRole("button", { name: "Mark as read" });
  expect(button).toBeDisabled();
  expect(
    screen.getByRole("button", { name: "Mark all as read" })
  ).toBeDisabled();
  await user.click(button);
  expect(
    global.fetch.mock.calls.filter(([, options]) => options?.method === "PATCH")
  ).toHaveLength(1);
  await act(async () => finish());
  await waitFor(() =>
    expect(screen.queryByText("Unread")).not.toBeInTheDocument()
  );
});
