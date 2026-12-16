import { Home } from "./components/Home";
import { ArtworkListings } from "./components/ArtworkListings";
import ArtworkListingForm from "./components/ArtworkListingForm";
import ArtworkListingDetails from "./components/ArtworkListingDetails";
import Login from "./components/Login";
import Register from "./components/Register";
import Account from "./components/Account";
import CreatorProfile from "./components/CreatorProfile";
import CreatorProfileForm from "./components/CreatorProfileForm";
import MyOrders from "./components/MyOrders";
import MyOffers from "./components/MyOffers";
import OrderDetails from "./components/OrderDetails";
import Favorites from "./components/Favorites";
import { Conversations, Conversation } from "./components/Chat";
import Notifications from "./components/Notifications";
import AdminModeration from "./components/AdminModeration";
import AdminDisputes from "./components/AdminDisputes";

const AppRoutes = [
  {
    index: true,
    element: <Home />,
  },
  {
    path: "/artworklistings",
    element: <ArtworkListings />,
  },
  {
    path: "/listings/new",
    element: <ArtworkListingForm />,
  },
  {
    path: "/listings/:id/edit",
    element: <ArtworkListingForm />,
  },
  {
    path: "/listings/:id",
    element: <ArtworkListingDetails />,
  },
  {
    path: "/account",
    element: <Account />,
  },
  {
    path: "/favorites",
    element: <Favorites />,
  },
  {
    path: "/orders",
    element: <MyOrders />,
  },
  {
    path: "/orders/:id",
    element: <OrderDetails />,
  },
  {
    path: "/offers",
    element: <MyOffers />,
  },
  {
    path: "/login",
    element: <Login />,
  },
  {
    path: "/register",
    element: <Register />,
  },
  {
    path: "/users/:id/edit",
    element: <CreatorProfileForm />,
  },
  {
    path: "/users/:id",
    element: <CreatorProfile />,
  },
  {
    path: "/messages",
    element: <Conversations />,
  },
  {
    path: "/messages/:id",
    element: <Conversation />,
  },
  {
    path: "/notifications",
    element: <Notifications />,
  },
  {
    path: "/admin/users",
    element: <AdminModeration key="users" section="users" />,
  },
  {
    path: "/admin/listings",
    element: <AdminModeration key="listings" section="listings" />,
  },
  {
    path: "/admin/disputes",
    element: <AdminDisputes />,
  },
];

export default AppRoutes;
