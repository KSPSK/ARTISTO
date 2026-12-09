import React, { useEffect, useState } from "react";
import "./OrderDispute.css";

function formatDate(value) {
  return new Date(value).toLocaleString("lt-LT");
}

// Lets the buyer or seller report a problem with an order and shows the
// report and the admin's decision to both of them.
export default function OrderDispute({ order, currentUserId }) {
  const [dispute, setDispute] = useState(null);
  const [status, setStatus] = useState("loading");
  const [retryCount, setRetryCount] = useState(0);
  const [showForm, setShowForm] = useState(false);
  const [reason, setReason] = useState("");
  const [isSending, setIsSending] = useState(false);
  const [error, setError] = useState("");
  const [message, setMessage] = useState("");

  useEffect(() => {
    const controller = new AbortController();
    setStatus("loading");

    async function loadDispute() {
      try {
        const response = await fetch(`/api/orders/${order.id}/dispute`, {
          signal: controller.signal,
        });

        // 404 means the order has no dispute yet.
        if (response.status === 404) {
          setDispute(null);
          setStatus("success");
          return;
        }

        if (!response.ok) {
          throw new Error("Failed to load the dispute.");
        }

        setDispute(await response.json());
        setStatus("success");
      } catch {
        if (!controller.signal.aborted) {
          setStatus("error");
        }
      }
    }

    loadDispute();

    return () => controller.abort();
  }, [order.id, retryCount]);

  async function sendReport(event) {
    event.preventDefault();
    setIsSending(true);
    setError("");
    setMessage("");

    try {
      const response = await fetch(`/api/orders/${order.id}/dispute`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ reason: reason.trim() }),
      });

      if (response.status === 409) {
        // The other side reported first, so show their report instead.
        const problem = await response.json().catch(() => null);
        setError(
          problem?.message || "A problem was already reported for this order."
        );
        setShowForm(false);
        setRetryCount((count) => count + 1);
        return;
      }

      if (!response.ok) {
        const problem = await response.json().catch(() => null);
        setError(problem?.message || "Something went wrong. Please try again.");
        return;
      }

      setDispute(await response.json());
      setShowForm(false);
      setReason("");
      setMessage("Your report was sent. An admin will review it.");
    } catch {
      setError("Unable to connect to the server. Please try again.");
    } finally {
      setIsSending(false);
    }
  }

  if (status === "loading") {
    return null;
  }

  if (status === "error") {
    return (
      <section className="order-dispute" aria-label="Problem with this order">
        <div className="alert alert-danger" role="alert">
          <p>Unable to load the problem report.</p>
          <button
            type="button"
            className="btn btn-outline-primary"
            onClick={() => setRetryCount((count) => count + 1)}
          >
            Try again
          </button>
        </div>
      </section>
    );
  }

  const canReport = !dispute && order.status !== "Cancelled";

  if (!dispute && !canReport) {
    return null;
  }

  return (
    <section className="order-dispute" aria-label="Problem with this order">
      <h3>Problem with this order</h3>

      {message && (
        <div className="alert alert-success" role="status">
          {message}
        </div>
      )}

      {error && (
        <div className="alert alert-danger" role="alert">
          {error}
        </div>
      )}

      {dispute && (
        <div className="order-dispute-report">
          <p className="order-dispute-meta">
            {String(dispute.reporterId) === String(currentUserId)
              ? "You reported a problem"
              : `${dispute.reporterDisplayName} reported a problem`}{" "}
            on {formatDate(dispute.createdAtUtc)}
          </p>
          <p className="order-dispute-reason">{dispute.reason}</p>

          {dispute.status === "Resolved" ? (
            <div className="order-dispute-decision">
              <p className="order-dispute-decision-title">Admin decision</p>
              <p className="order-dispute-decision-text">
                {dispute.resolution}
              </p>
              {dispute.resolvedAtUtc && (
                <p className="order-dispute-meta">
                  Resolved on {formatDate(dispute.resolvedAtUtc)}
                </p>
              )}
            </div>
          ) : (
            <p className="order-dispute-waiting">
              Waiting for an admin to review it.
            </p>
          )}
        </div>
      )}

      {canReport && !showForm && (
        <>
          <p className="order-dispute-hint">
            Something went wrong with this order? Tell us and an admin will
            review it.
          </p>
          <button
            type="button"
            className="btn btn-outline-danger"
            onClick={() => {
              setShowForm(true);
              setError("");
            }}
          >
            Report a problem
          </button>
        </>
      )}

      {canReport && showForm && (
        <form onSubmit={sendReport}>
          <label htmlFor="disputeReason" className="form-label">
            What went wrong?
          </label>
          <textarea
            id="disputeReason"
            className="form-control mb-2"
            rows={3}
            maxLength={1000}
            value={reason}
            onChange={(event) => setReason(event.target.value)}
          />
          <div className="order-dispute-actions">
            <button
              type="submit"
              className="btn btn-danger"
              disabled={isSending || !reason.trim()}
            >
              Send report
            </button>
            <button
              type="button"
              className="btn btn-outline-secondary"
              disabled={isSending}
              onClick={() => setShowForm(false)}
            >
              Cancel
            </button>
          </div>
        </form>
      )}
    </section>
  );
}
