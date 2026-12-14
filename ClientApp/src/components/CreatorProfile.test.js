import React from "react";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import CreatorProfile from "./CreatorProfile";
import { useAuth } from "../AuthContext";
import { jsonResponse } from "../testUtils";

jest.mock("../AuthContext", () => ({ useAuth: jest.fn() }));

const visitor = { id: 1, displayName: "Ona" };

const creator = {
  id: 2,
  displayName: "Geronimo",
  username: "geronimo",
  city: "Kaunas",
  description: "Painter and printmaker.",
  followerCount: 128,
  followingCount: 37,
  isFollowing: false,
};

const follower = {
  id: 5,
  displayName: "Jonas",
  username: "jonas",
  city: "Vilnius",
  description: "",
  followerCount: 0,
  followingCount: 1,
  isFollowing: false,
};

const creatorListings = [
  { id: 3, title: "Sunset over Vilnius", price: 120, imageUrl: null },
  { id: 4, title: "Neon river", price: 25.5, imageUrl: null },
];

const noReviews = {
  rank: "New",
  averageRating: null,
  reviewCount: 0,
  completedSalesCount: 0,
  reviews: [],
};

const someReviews = {
  rank: "Rising",
  averageRating: 4.5,
  reviewCount: 2,
  completedSalesCount: 6,
  reviews: [
    {
      id: 11,
      reviewerId: 5,
      reviewerDisplayName: "Jonas",
      rating: 5,
      comment: "Even better in person.",
      createdAtUtc: "2026-11-22T10:00:00Z",
      artworkListingId: 3,
      artworkTitle: "Sunset over Vilnius",
    },
    {
      id: 12,
      reviewerId: 6,
      reviewerDisplayName: "Rasa",
      rating: 4,
      comment: null,
      createdAtUtc: "2026-11-10T10:00:00Z",
      artworkListingId: 4,
      artworkTitle: "Neon river",
    },
  ],
};

function LoginPage() {
  const location = useLocation();

  return <p>Login page {location.pathname}</p>;
}

function renderProfile(state) {
  return render(
    <MemoryRouter initialEntries={[{ pathname: "/users/2", state }]}>
      <Routes>
        <Route path="/users/:id" element={<CreatorProfile />} />
        <Route path="/login" element={<LoginPage />} />
      </Routes>
    </MemoryRouter>
  );
}

function signIn(user) {
  useAuth.mockReturnValue({ user, isLoading: false });
}

// Answers every request the profile page makes. `answers` replaces the reply
// to the profile, listings, reviews, connections (followers or following) or
// follow request.
function mockProfileApi(answers = {}) {
  const reply = {
    profile: (url) => jsonResponse(url === "/api/users/5" ? follower : creator),
    listings: () => jsonResponse(creatorListings),
    reviews: () => jsonResponse(noReviews),
    connections: () => jsonResponse({ items: [], totalCount: 0 }),
    follow: () => jsonResponse(null, 204),
    ...answers,
  };

  global.fetch = jest.fn((url) => {
    if (url.endsWith("/follow")) return reply.follow(url);
    if (url.endsWith("/artworklistings")) return reply.listings(url);
    if (url.endsWith("/reviews")) return reply.reviews(url);
    if (/\/(followers|following)\?/.test(url)) return reply.connections(url);
    return reply.profile(url);
  });
}

function requestsTo(pattern) {
  return global.fetch.mock.calls.filter(([url]) => pattern.test(url));
}

async function openProfile({ as = visitor, state, ...answers } = {}) {
  signIn(as);
  mockProfileApi(answers);
  renderProfile(state);
  await screen.findByRole("heading", { name: "Geronimo" });
}

beforeEach(() => {
  signIn(null);
  mockProfileApi();
});

describe("loading the profile", () => {
  it("shows a loading message while the profile is requested", () => {
    global.fetch = jest.fn(() => new Promise(() => {}));

    renderProfile();

    expect(screen.getByRole("status")).toHaveTextContent("Loading profile...");
    expect(global.fetch).toHaveBeenCalledWith(
      "/api/users/2",
      expect.anything()
    );
  });

  it("says the profile was not found and links back to the listings", async () => {
    mockProfileApi({ profile: () => jsonResponse(null, 404) });

    renderProfile();

    expect(
      await screen.findByRole("heading", { name: "Profile not found" })
    ).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Back to listings" })
    ).toHaveAttribute("href", "/artworklistings");
    expect(requestsTo(/artworklistings$/)).toHaveLength(0);
  });

  it("shows an error and loads the profile again after Try again", async () => {
    const user = userEvent.setup();
    mockProfileApi({
      profile: jest
        .fn()
        .mockImplementationOnce(() => jsonResponse(null, 500))
        .mockImplementation(() => jsonResponse(creator)),
    });
    renderProfile();

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Unable to load the profile. Please try again."
    );

    await user.click(screen.getByRole("button", { name: "Try again" }));

    expect(
      await screen.findByRole("heading", { name: "Geronimo" })
    ).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("still shows the profile when its listings cannot be loaded", async () => {
    await openProfile({ listings: () => jsonResponse(null, 500) });

    expect(screen.getByText("No listings yet.")).toBeInTheDocument();
  });
});

describe("profile information", () => {
  it("shows who the creator is", async () => {
    await openProfile();

    expect(screen.getByText("@geronimo")).toBeInTheDocument();
    expect(screen.getByText("Kaunas")).toBeInTheDocument();
    expect(screen.getByText("Painter and printmaker.")).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "128 followers" })
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "37 following" })
    ).toBeInTheDocument();
  });

  it.each([
    [1, "1 follower"],
    [0, "0 followers"],
    [undefined, "0 followers"],
  ])("writes a follower count of %s as %s", async (followerCount, label) => {
    await openProfile({
      profile: () => jsonResponse({ ...creator, followerCount }),
    });

    expect(screen.getByRole("button", { name: label })).toBeInTheDocument();
  });

  it("says when the creator has written no description", async () => {
    await openProfile({
      profile: () => jsonResponse({ ...creator, description: "  " }),
    });

    expect(screen.getByText("No description provided.")).toBeInTheDocument();
  });

  it("lists the creator's artworks with links to them", async () => {
    await openProfile();

    expect(
      screen.getByRole("heading", { name: "Sunset over Vilnius" })
    ).toBeInTheDocument();
    expect(screen.getByText("120 €")).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Neon river" })
    ).toBeInTheDocument();
    expect(
      screen
        .getAllByRole("link", { name: "Open listing" })
        .map((link) => link.getAttribute("href"))
    ).toEqual(["/listings/3", "/listings/4"]);
    expect(requestsTo(/artworklistings$/)).toEqual([
      ["/api/users/2/artworklistings", expect.anything()],
    ]);
  });

  it("says when the creator has no listings", async () => {
    await openProfile({ listings: () => jsonResponse([]) });

    expect(screen.getByText("No listings yet.")).toBeInTheDocument();
    expect(
      screen.queryByRole("link", { name: "Open listing" })
    ).not.toBeInTheDocument();
  });

  it("shows the message passed from the previous page", async () => {
    await openProfile({ state: { message: "Profile updated." } });

    expect(screen.getByText("Profile updated.")).toBeInTheDocument();
  });
});

describe("rank and reviews", () => {
  async function reputation() {
    const section = within(
      screen.getByRole("region", { name: "Reviews and reputation" })
    );
    await section.findByText("Creator rank");
    return section;
  }

  it.each(["New", "Rising", "Trusted"])(
    "shows the %s rank that the server returns",
    async (rank) => {
      await openProfile({
        reviews: () => jsonResponse({ ...noReviews, rank }),
      });

      const section = await reputation();
      expect(section.getByText(rank)).toBeInTheDocument();
      expect(requestsTo(/reviews$/)).toEqual([
        ["/api/users/2/reviews", expect.anything()],
      ]);
    }
  );

  it("shows the rating, the sales and each review", async () => {
    await openProfile({ reviews: () => jsonResponse(someReviews) });

    const section = await reputation();
    expect(section.getByText("4.5 / 5")).toBeInTheDocument();
    expect(section.getByText("6")).toBeInTheDocument();
    const [first, second] = section.getAllByRole("listitem");
    expect(first).toHaveTextContent("Jonas · 5 / 5");
    expect(first).toHaveTextContent("Even better in person.");
    expect(
      within(first).getByRole("link", { name: "Sunset over Vilnius" })
    ).toHaveAttribute("href", "/listings/3");
    expect(within(second).getByRole("link", { name: "Rasa" })).toHaveAttribute(
      "href",
      "/users/6"
    );
  });

  it("says when the creator has no ratings or reviews", async () => {
    await openProfile();

    const section = await reputation();
    expect(section.getByText("No ratings yet")).toBeInTheDocument();
    expect(section.getByText("No reviews yet.")).toBeInTheDocument();
  });

  it("keeps the profile usable when the reviews cannot be loaded", async () => {
    const user = userEvent.setup();
    await openProfile({
      reviews: jest
        .fn()
        .mockImplementationOnce(() => jsonResponse(null, 500))
        .mockImplementation(() => jsonResponse(someReviews)),
    });

    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(screen.queryByText("Creator rank")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Follow" })).toBeEnabled();

    await user.click(screen.getByRole("button", { name: "Try again" }));

    const section = await reputation();
    expect(section.getByText("Rising")).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });
});

describe("own profile and other people's profiles", () => {
  it("offers editing on the user's own profile and nothing to follow", async () => {
    await openProfile({ as: { id: 2, displayName: "Geronimo" } });

    expect(screen.getByRole("link", { name: "Edit profile" })).toHaveAttribute(
      "href",
      "/users/2/edit"
    );
    expect(
      screen.queryByRole("button", { name: "Follow" })
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Send message" })
    ).not.toBeInTheDocument();
  });

  it("offers following and messaging on someone else's profile", async () => {
    await openProfile();

    expect(screen.getByRole("button", { name: "Follow" })).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Send message" })
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("link", { name: "Edit profile" })
    ).not.toBeInTheDocument();
  });
});

describe("following the creator", () => {
  it("follows the creator and counts the new follower", async () => {
    const user = userEvent.setup();
    await openProfile();

    await user.click(screen.getByRole("button", { name: "Follow" }));

    expect(
      await screen.findByRole("button", { name: "Unfollow" })
    ).toBeEnabled();
    expect(
      screen.getByRole("button", { name: "129 followers" })
    ).toBeInTheDocument();
    expect(requestsTo(/follow$/)).toEqual([
      ["/api/users/2/follow", { method: "PUT" }],
    ]);
  });

  it("unfollows the creator and lowers the count", async () => {
    const user = userEvent.setup();
    await openProfile({
      profile: () => jsonResponse({ ...creator, isFollowing: true }),
    });

    await user.click(screen.getByRole("button", { name: "Unfollow" }));

    expect(await screen.findByRole("button", { name: "Follow" })).toBeEnabled();
    expect(
      screen.getByRole("button", { name: "127 followers" })
    ).toBeInTheDocument();
    expect(requestsTo(/follow$/)).toEqual([
      ["/api/users/2/follow", { method: "DELETE" }],
    ]);
  });

  it("sends a logged-out visitor to log in without calling the server", async () => {
    const user = userEvent.setup();
    await openProfile({ as: null });

    await user.click(screen.getByRole("button", { name: "Follow" }));

    expect(screen.getByText("Login page /login")).toBeInTheDocument();
    expect(requestsTo(/follow$/)).toHaveLength(0);
  });

  it("sends the user to log in when the session has expired", async () => {
    const user = userEvent.setup();
    await openProfile({ follow: () => jsonResponse(null, 401) });

    await user.click(screen.getByRole("button", { name: "Follow" }));

    expect(await screen.findByText("Login page /login")).toBeInTheDocument();
  });

  it.each([
    ["the server fails", () => jsonResponse(null, 500)],
    ["the server cannot be reached", () => Promise.reject(new TypeError())],
  ])("shows an error and changes nothing when %s", async (_case, follow) => {
    const user = userEvent.setup();
    await openProfile({ follow });

    await user.click(screen.getByRole("button", { name: "Follow" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Unable to update follow. Please try again."
    );
    expect(screen.getByRole("button", { name: "Follow" })).toBeEnabled();
    expect(
      screen.getByRole("button", { name: "128 followers" })
    ).toBeInTheDocument();
  });

  it("disables the button while the change is being saved", async () => {
    const user = userEvent.setup();
    await openProfile({ follow: () => new Promise(() => {}) });

    await user.click(screen.getByRole("button", { name: "Follow" }));

    expect(screen.getByRole("button", { name: "Follow" })).toBeDisabled();
  });
});

describe("followers and following lists", () => {
  const oneFollower = () => jsonResponse({ items: [follower], totalCount: 1 });

  it("lists the followers with links to their profiles", async () => {
    const user = userEvent.setup();
    await openProfile({ connections: oneFollower });

    await user.click(screen.getByRole("button", { name: "128 followers" }));

    expect(await screen.findByRole("link", { name: "Jonas" })).toHaveAttribute(
      "href",
      "/users/5"
    );
    expect(screen.getByText("@jonas")).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Followers" })
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "128 followers", pressed: true })
    ).toBeInTheDocument();
    expect(requestsTo(/followers/)).toEqual([
      ["/api/users/2/followers?page=1&pageSize=20", expect.anything()],
    ]);
  });

  it("lists the people the creator follows", async () => {
    const user = userEvent.setup();
    await openProfile({ connections: oneFollower });

    await user.click(screen.getByRole("button", { name: "37 following" }));

    expect(
      await screen.findByRole("link", { name: "Jonas" })
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Following" })
    ).toBeInTheDocument();
    expect(requestsTo(/following/)).toEqual([
      ["/api/users/2/following?page=1&pageSize=20", expect.anything()],
    ]);
  });

  it("hides the list when the same count is clicked again", async () => {
    const user = userEvent.setup();
    await openProfile({ connections: oneFollower });
    await user.click(screen.getByRole("button", { name: "128 followers" }));
    await screen.findByRole("link", { name: "Jonas" });

    await user.click(screen.getByRole("button", { name: "128 followers" }));

    expect(
      screen.queryByRole("heading", { name: "Followers" })
    ).not.toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "128 followers", pressed: false })
    ).toBeInTheDocument();
  });

  it.each([
    ["128 followers", "No followers yet."],
    ["37 following", "Not following anyone yet."],
  ])("says when the list behind %s is empty", async (button, message) => {
    const user = userEvent.setup();
    await openProfile();

    await user.click(screen.getByRole("button", { name: button }));

    expect(await screen.findByText(message)).toBeInTheDocument();
  });

  it("shows an error and loads the list again after Try again", async () => {
    const user = userEvent.setup();
    await openProfile({
      connections: jest
        .fn()
        .mockImplementationOnce(() => jsonResponse(null, 500))
        .mockImplementation(oneFollower),
    });

    await user.click(screen.getByRole("button", { name: "128 followers" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Unable to load followers. Please try again."
    );

    await user.click(screen.getByRole("button", { name: "Try again" }));

    expect(
      await screen.findByRole("link", { name: "Jonas" })
    ).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("pages through a list that does not fit on one page", async () => {
    const user = userEvent.setup();
    await openProfile({
      connections: () => jsonResponse({ items: [follower], totalCount: 45 }),
    });
    await user.click(screen.getByRole("button", { name: "128 followers" }));
    const pages = within(
      await screen.findByRole("navigation", { name: "Followers pages" })
    );

    expect(pages.getByText("Page 1 of 3")).toBeInTheDocument();
    expect(pages.getByRole("button", { name: "Previous" })).toBeDisabled();

    await user.click(pages.getByRole("button", { name: "Next" }));
    await screen.findByText("Page 2 of 3");
    await user.click(screen.getByRole("button", { name: "Next" }));

    expect(await screen.findByText("Page 3 of 3")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Next" })).toBeDisabled();

    await user.click(screen.getByRole("button", { name: "Previous" }));

    expect(await screen.findByText("Page 2 of 3")).toBeInTheDocument();
    expect(requestsTo(/followers/).map(([url]) => url)).toEqual([
      "/api/users/2/followers?page=1&pageSize=20",
      "/api/users/2/followers?page=2&pageSize=20",
      "/api/users/2/followers?page=3&pageSize=20",
      "/api/users/2/followers?page=2&pageSize=20",
    ]);
  });

  it("shows no page buttons when the list fits on one page", async () => {
    const user = userEvent.setup();
    await openProfile({ connections: oneFollower });

    await user.click(screen.getByRole("button", { name: "128 followers" }));

    await screen.findByRole("link", { name: "Jonas" });
    expect(screen.queryByRole("navigation")).not.toBeInTheDocument();
  });

  it("loads the followers again after the user follows the creator", async () => {
    const user = userEvent.setup();
    await openProfile({ connections: oneFollower });
    await user.click(screen.getByRole("button", { name: "128 followers" }));
    await screen.findByRole("link", { name: "Jonas" });

    await user.click(screen.getByRole("button", { name: "Follow" }));

    await screen.findByRole("button", { name: "Unfollow" });
    expect(requestsTo(/followers/)).toHaveLength(2);
  });

  it("keeps a single Send message button while a list is open", async () => {
    const user = userEvent.setup();
    await openProfile({ connections: oneFollower });

    await user.click(screen.getByRole("button", { name: "128 followers" }));
    await screen.findByRole("link", { name: "Jonas" });
    await user.click(screen.getByRole("button", { name: "37 following" }));
    await screen.findByRole("heading", { name: "Following" });

    expect(
      screen.getAllByRole("button", { name: "Send message" })
    ).toHaveLength(1);
    expect(
      screen.getAllByRole("heading", { name: "Reviews and reputation" })
    ).toHaveLength(1);
  });

  it("opens a follower's profile and closes the list", async () => {
    const user = userEvent.setup();
    await openProfile({ connections: oneFollower });
    await user.click(screen.getByRole("button", { name: "128 followers" }));

    await user.click(await screen.findByRole("link", { name: "Jonas" }));

    expect(
      await screen.findByRole("heading", { name: "Jonas" })
    ).toBeInTheDocument();
    expect(screen.getByText("@jonas")).toBeInTheDocument();
    expect(
      screen.queryByRole("heading", { name: "Followers" })
    ).not.toBeInTheDocument();
  });
});
