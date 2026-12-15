import React, { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { useAuth } from "../AuthContext";
import AdminNavigation from "./AdminNavigation";
import "./AdminDisputes.css";

const filters = [
  { value: "Open", label: "Open" },
  { value: "Resolved", label: "Resolved" },
  { value: "", label: "All" },
];

function formatDate(value) {
  return new Date(value).toLocaleString("lt-LT");
}

// Lets an admin review reported problems and resolve the open ones.
export default function AdminDisputes() {
  const { user, isLoading: authLoading } = useAuth();
  const [filter, setFilter] = useState("Open");
  const [disputes, setDisputes] = useState([]);
  const [status, setStatus] = useState("loading");
  const [retryCount, setRetryCount] = useState(0);
  const [notice, setNotice] = useState("");

  const isAdmin = Boolean(user?.isAdmin);

  useEffect(() => {
    if (!isAdmin) {
      return;
    }

    const controller = new AbortController();
    setStatus("loading");

    async function loadDisputes() {
      try {
        const query = filter ? `?status=${filter}` : "";
        const response = await fetch(`/api/disputes${query}`, {
          signal: controller.signal,
        });

        if (response.status === 403) {
          setStatus("forbidden");
          return;
        }

        if (!response.ok) {
          throw new Error("Failed to load disputes.");
        }

        setDisputes(await response.json());
        setStatus("success");
      } catch {
        if (!controller.signal.aborted) {
          setStatus("error");
        }
      }
    }

    loadDisputes();

    return () => controller.abort();
  }, [isAdmin, filter, retryCount]);

  function handleResolved(updated) {
    setNotice(`The dispute for order #${updated.orderId} was resolved.`);
    // A resolved dispute no longer belongs under the Open filter.
    setDisputes((current) =>
      filter === "Open"
        ? current.filter((dispute) => dispute.id !== updated.id)
        : current.map((dispute) =>
            dispute.id === updated.id ? updated : dispute
          )
    );
  }

  function handleConflict(dispute) {
    setNotice(
      `Another admin already resolved the dispute for order #${dispute.orderId}. The list was refreshed.`
    );
    setRetryCount((count) => count + 1);
  }

  if (authLoading) {
    return (
      <p className="admin-disputes" role="status">
        Checking your session...
      </p>
    );
  }

  if (!user) {
    return (
      <main className="admin-disputes">
        <h1>Disputes</h1>
        <p className="admin-disputes-muted">Log in to see this page.</p>
        <Link className="btn btn-dark" to="/login">
          Log in
        </Link>
      </main>
    );
  }

  if (!isAdmin || status === "forbidden") {
    return (
      <main className="admin-disputes">
        <h1>Disputes</h1>
        <p className="admin-disputes-muted">This page is only for admins.</p>
      </main>
    );
  }

  return (
    <main className="admin-disputes">
      <h1>Disputes</h1>
      <AdminNavigation />

      <div
        className="admin-disputes-filters"
        role="group"
        aria-label="Filter disputes"
      >
        {filters.map((option) => (
          <button
            key={option.label}
            type="button"
            className={`btn ${filter === option.value ? "btn-dark" : "btn-outline-dark"}`}
            aria-pressed={filter === option.value}
            onClick={() => {
              setFilter(option.value);
              setNotice("");
            }}
          >
            {option.label}
          </button>
        ))}
      </div>

      {notice && (
        <div className="alert alert-info" role="status">
          {notice}
        </div>
      )}
      {status === "loading" && <p role="status">Loading disputes...</p>}

      {status === "error" && (
        <div className="alert alert-danger" role="alert">
          <p>Unable to load disputes.</p>
          <button
            type="button"
            className="btn btn-outline-dark"
            onClick={() => setRetryCount((count) => count + 1)}
          >
            Try again
          </button>
        </div>
      )}

      {status === "success" && disputes.length === 0 && (
        <p className="admin-disputes-muted">
          {filter === "Open"
            ? "There are no open disputes."
            : "There are no disputes here."}
        </p>
      )}

      {status === "success" && disputes.length > 0 && (
        <ul className="admin-disputes-list">
          {disputes.map((dispute) => (
            <li key={dispute.id}>
              <DisputeCard
                dispute={dispute}
                adminId={user.id}
                onResolved={handleResolved}
                onConflict={handleConflict}
              />
            </li>
          ))}
        </ul>
      )}
    </main>
  );
}

function DisputeCard({ dispute, adminId, onResolved, onConflict }) {
  const [resolution, setResolution] = useState("");
  const [isSending, setIsSending] = useState(false);
  const [error, setError] = useState("");

  const reporterRole =
    String(dispute.reporterId) === String(dispute.buyerId) ? "buyer" : "seller";
  const isOwnOrder =
    String(dispute.buyerId) === String(adminId) ||
    String(dispute.sellerId) === String(adminId);
  const isOpen = dispute.status === "Open";

  async function resolve(event) {
    event.preventDefault();
    setIsSending(true);
    setError("");

    try {
      const response = await fetch(`/api/disputes/${dispute.id}/resolve`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ resolution: resolution.trim() }),
      });

      if (response.status === 409) {
        // Another admin resolved it first, so reload the list.
        onConflict(dispute);
        return;
      }

      if (!response.ok) {
        const problem = await response.json().catch(() => null);
        setError(
          problem?.message ||
            (response.status === 403
              ? "You cannot resolve this dispute."
              : "Something went wrong. Please try again.")
        );
        return;
      }

      onResolved(await response.json());
    } catch {
      setError("Unable to connect to the server. Please try again.");
    } finally {
      setIsSending(false);
    }
  }

  return (
    <article
      className="admin-dispute"
      aria-label={`Dispute for order #${dispute.orderId}`}
    >
      <div className="admin-dispute-header">
        <h2>
          Order #{dispute.orderId}: {dispute.artworkTitle}
        </h2>
        <span
          className={`admin-dispute-status admin-dispute-status-${dispute.status.toLowerCase()}`}
        >
          {dispute.status}
        </span>
      </div>

      <p className="admin-dispute-meta">
        Reported by {dispute.reporterDisplayName} ({reporterRole}) on{" "}
        {formatDate(dispute.createdAtUtc)} ·{" "}
        <Link to={`/users/${dispute.buyerId}`}>Buyer</Link> ·{" "}
        <Link to={`/users/${dispute.sellerId}`}>Seller</Link>
      </p>
      <p className="admin-dispute-reason">{dispute.reason}</p>

      {!isOpen && (
        <div className="admin-dispute-decision">
          <p className="admin-dispute-decision-title">Decision</p>
          <p className="admin-dispute-decision-text">{dispute.resolution}</p>
          {dispute.resolvedAtUtc && (
            <p className="admin-dispute-meta">
              Resolved by {dispute.resolvedByAdminDisplayName || "an admin"} on{" "}
              {formatDate(dispute.resolvedAtUtc)}
            </p>
          )}
        </div>
      )}

      {isOpen && isOwnOrder && (
        <p className="admin-disputes-muted">
          You are the buyer or the seller in this order, so another admin has to
          resolve it.
        </p>
      )}

      {isOpen && !isOwnOrder && (
        <form onSubmit={resolve}>
          {error && (
            <div className="alert alert-danger" role="alert">
              {error}
            </div>
          )}
          <label htmlFor={`resolution-${dispute.id}`} className="form-label">
            Decision
          </label>
          <textarea
            id={`resolution-${dispute.id}`}
            className="form-control mb-2"
            rows={3}
            maxLength={1000}
            value={resolution}
            onChange={(event) => setResolution(event.target.value)}
          />
          <button
            type="submit"
            className="btn btn-dark"
            disabled={isSending || !resolution.trim()}
          >
            Resolve dispute
          </button>
        </form>
      )}
    </article>
  );
}
