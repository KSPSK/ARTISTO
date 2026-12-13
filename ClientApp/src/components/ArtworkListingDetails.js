import React, { useEffect, useState } from "react";
import { Link, useLocation, useNavigate, useParams } from "react-router-dom";
import { ListingImage } from "./ListingImage";
import OfferForm from "./OfferForm";
import { useAuth } from "../AuthContext";
import "./ArtworkListingDetails.css";
import { returnToListings } from "../listingsSearch";

const categoryLabels = {
  Painting: "Painting",
  Drawing: "Drawing",
  Photography: "Photography",
  Sculpture: "Sculpture",
  DigitalArt: "Digital art",
  Other: "Other",
};

export default function ArtworkListingDetails() {
  const { id } = useParams();
  const location = useLocation();
  const navigate = useNavigate();
  const { user, isLoading: authLoading } = useAuth();
  const message = location.state?.message;
  const listingsPath = returnToListings(location.state);

  const [listing, setListing] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [notFound, setNotFound] = useState(false);
  const [retryCount, setRetryCount] = useState(0);
  const [pickupNotes, setPickupNotes] = useState("");
  const [isOrdering, setIsOrdering] = useState(false);
  const [orderError, setOrderError] = useState("");
  const [orderMessage, setOrderMessage] = useState("");
  const [socialAction, setSocialAction] = useState("");
  const [socialError, setSocialError] = useState("");

  useEffect(() => {
    const controller = new AbortController();

    async function loadListing() {
      setLoading(true);
      setError("");
      setNotFound(false);
      setListing(null);

      try {
        const response = await fetch(`/api/artworklistings/${id}`, {
          signal: controller.signal,
        });

        if (response.status === 404) {
          setNotFound(true);
          return;
        }

        if (!response.ok) {
          throw new Error("Failed to load listing.");
        }

        const data = await response.json();

        if (!controller.signal.aborted) {
          setListing(data);
        }
      } catch (err) {
        if (!controller.signal.aborted) {
          setError("Unable to load the listing. Please try again.");
        }
      } finally {
        if (!controller.signal.aborted) {
          setLoading(false);
        }
      }
    }

    loadListing();

    return () => controller.abort();
  }, [id, retryCount]);

  async function handleBuy() {
    setIsOrdering(true);
    setOrderError("");
    setOrderMessage("");

    try {
      const response = await fetch("/api/orders", {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
        },
        body: JSON.stringify({
          artworkListingId: listing.id,
          pickupNotes: pickupNotes.trim() || null,
        }),
      });

      if (response.status === 401) {
        setOrderError("Please log in to buy this artwork.");
        return;
      }

      if (!response.ok) {
        const problem = await response.json().catch(() => null);
        setOrderError(
          problem?.message || "Unable to place the order. Please try again."
        );
        return;
      }

      const order = await response.json();
      navigate(`/orders/${order.id}`, {
        state: { message: "Order placed! Arrange the pickup with the seller." },
      });
    } catch {
      setOrderError("Unable to connect to the server. Please try again.");
    } finally {
      setIsOrdering(false);
    }
  }

  async function toggleSocialAction(action) {
    if (!user) {
      navigate("/login");
      return;
    }

    const isLikeAction = action === "like";
    const isActive = isLikeAction ? listing.isLiked : listing.isSaved;

    setSocialAction(action);
    setSocialError("");

    try {
      const response = await fetch(
        `/api/artworklistings/${listing.id}/${action}`,
        {
          method: isActive ? "DELETE" : "PUT",
        }
      );

      if (response.status === 401) {
        navigate("/login");
        return;
      }

      if (!response.ok) {
        throw new Error(`Unable to update ${action}.`);
      }

      setListing((current) => {
        if (isLikeAction) {
          return {
            ...current,
            isLiked: !isActive,
            likeCount: Math.max(
              0,
              (current.likeCount ?? 0) + (isActive ? -1 : 1)
            ),
          };
        }

        return {
          ...current,
          isSaved: !isActive,
        };
      });
    } catch {
      setSocialError(
        action === "like"
          ? "Unable to update like. Please try again."
          : "Unable to update favorites. Please try again."
      );
    } finally {
      setSocialAction("");
    }
  }

  if (loading) {
    return (
      <div className="listing-details listing-details-status" role="status">
        Loading listing...
      </div>
    );
  }

  if (notFound) {
    return (
      <div className="listing-details listing-details-status">
        <h1>Listing not found</h1>
        <p>This listing does not exist or has been removed.</p>

        <Link to={listingsPath} className="btn btn-secondary">
          Back to listings
        </Link>
      </div>
    );
  }

  if (error) {
    return (
      <div className="listing-details listing-details-status">
        <h1>Something went wrong</h1>
        <p role="alert">{error}</p>

        <div className="listing-details-actions">
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => setRetryCount((count) => count + 1)}
          >
            Try again
          </button>

          <Link to={listingsPath} className="btn btn-secondary">
            Back to listings
          </Link>
        </div>
      </div>
    );
  }

  if (!listing) {
    return null;
  }

  const formattedPrice = new Intl.NumberFormat("lt-LT", {
    style: "currency",
    currency: "EUR",
  }).format(listing.price);
  const isOwner =
    listing.userId != null && String(listing.userId) === String(user?.id);

  const canBuy =
    user != null &&
    listing.userId != null &&
    !isOwner &&
    listing.status === "Available" &&
    listing.localPickupAvailable;
  const canOffer =
    listing.userId != null &&
    !isOwner &&
    listing.status === "Available" &&
    listing.localPickupAvailable;

  return (
    <main className="listing-details">
      {message && (
        <div className="alert alert-success" role="status">
          {message}
        </div>
      )}

      <Link to={listingsPath} className="listing-details-back">
        ← Back to listings
      </Link>

      <div className="listing-details-grid">
        <ListingImage imageUrl={listing.imageUrl} title={listing.title} large />

        <div className="listing-details-content">
          <h1>{listing.title}</h1>

          <p className="listing-details-price">{formattedPrice}</p>

          <div className="listing-details-actions">
            <button
              type="button"
              className="listing-social-button"
              aria-pressed={Boolean(listing.isLiked)}
              disabled={socialAction !== ""}
              onClick={() => toggleSocialAction("like")}
            >
              {listing.isLiked ? "Unlike" : "Like"} ({listing.likeCount ?? 0})
            </button>

            <button
              type="button"
              className="listing-social-button"
              aria-pressed={Boolean(listing.isSaved)}
              disabled={socialAction !== ""}
              onClick={() => toggleSocialAction("favorite")}
            >
              {listing.isSaved ? "Remove from favorites" : "Save to favorites"}
            </button>
          </div>

          {socialError && (
            <p className="text-danger" role="alert">
              {socialError}
            </p>
          )}

          <dl className="listing-details-info">
            <div>
              <dt>Creator</dt>
              <dd>
                {listing.userId ? (
                  <Link to={`/users/${listing.userId}`}>
                    {listing.creatorName}
                  </Link>
                ) : (
                  listing.creatorName
                )}
              </dd>
            </div>

            <div>
              <dt>Category</dt>
              <dd>{categoryLabels[listing.category] || listing.category}</dd>
            </div>

            <div>
              <dt>Local pickup</dt>
              <dd>
                {listing.localPickupAvailable ? "Available" : "Not available"}
              </dd>
            </div>

            <div>
              <dt>Status</dt>
              <dd>{listing.status}</dd>
            </div>
          </dl>

          <h2>Description</h2>
          <p className="listing-details-description">
            {listing.description?.trim()
              ? listing.description
              : "No description provided."}
          </p>

          {orderMessage && (
            <div className="alert alert-success" role="status">
              {orderMessage}
            </div>
          )}

          {orderError && (
            <div className="alert alert-danger" role="alert">
              {orderError}
            </div>
          )}

          {canBuy && (
            <div className="listing-details-buy">
              <label htmlFor="pickupNotes" className="form-label">
                Pickup notes (optional)
              </label>
              <textarea
                id="pickupNotes"
                className="form-control mb-2"
                rows={2}
                maxLength={1000}
                value={pickupNotes}
                onChange={(event) => setPickupNotes(event.target.value)}
                placeholder="For example: I can pick it up on Saturday afternoon."
              />
              <button
                type="button"
                className="btn btn-primary"
                onClick={handleBuy}
                disabled={isOrdering}
              >
                {isOrdering ? "Placing order..." : "Buy now"}
              </button>
            </div>
          )}

          {user && canOffer && (
            <OfferForm
              key={`${listing.id}:${user.id}`}
              listingId={listing.id}
            />
          )}

          {!authLoading && !user && canOffer && (
            <p className="text-muted">
              <Link to="/login">Log in</Link> to buy or make an offer on this
              artwork.
            </p>
          )}

          {isOwner && (
            <div className="listing-details-actions">
              <Link
                to={`/listings/${listing.id}/edit`}
                className="btn btn-primary"
                state={
                  location.state?.listingsPath || location.state?.fromSearch
                    ? {
                        fromSearch: location.state?.fromSearch,
                        listingsPath: location.state?.listingsPath,
                      }
                    : undefined
                }
              >
                Edit listing
              </Link>
            </div>
          )}
        </div>
      </div>
    </main>
  );
}
