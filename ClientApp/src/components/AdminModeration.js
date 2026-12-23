import React, { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { useAuth } from "../AuthContext";
import AdminNavigation from "./AdminNavigation";
import "./AdminDisputes.css";

export default function AdminModeration({ section }) {
  const { user, isLoading } = useAuth();
  const users = section === "users";
  const [rows, setRows] = useState([]);
  const [search, setSearch] = useState("");
  const [query, setQuery] = useState("");
  const [status, setStatus] = useState("loading");
  const [retry, setRetry] = useState(0);
  const [pending, setPending] = useState(null);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const endpoint = "/api/admin/" + section;

  useEffect(() => {
    if (!user?.isAdmin || isLoading) return;
    const controller = new AbortController();
    setStatus("loading");
    setPending(null);
    setError("");
    setNotice("");
    const suffix = query ? "?search=" + encodeURIComponent(query) : "";
    fetch(endpoint + suffix, { signal: controller.signal })
      .then(async (response) => {
        if (controller.signal.aborted) return;
        if ([401, 403].includes(response.status)) {
          setStatus("forbidden");
          return;
        }
        if (!response.ok) throw new Error();
        const data = await response.json();
        if (!controller.signal.aborted) {
          setRows(data);
          setStatus("ready");
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) setStatus("failed");
      });
    return () => controller.abort();
  }, [endpoint, user?.id, user?.isAdmin, isLoading, query, retry]);

  async function confirmAction(row) {
    setSaving(true);
    setError("");
    try {
      const url = endpoint + "/" + row.id;
      const response = users
        ? await fetch(url + "/blocked", {
            method: "PUT",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(!row.isBlocked),
          })
        : await fetch(url, { method: "DELETE" });
      if (!response.ok) throw new Error();
      setRows((current) =>
        users
          ? current.map((item) =>
              item.id === row.id ? { ...item, isBlocked: !row.isBlocked } : item
            )
          : current.filter((item) => item.id !== row.id)
      );
      setNotice(
        users
          ? row.displayName +
              (row.isBlocked ? " was unblocked." : " was blocked.")
          : row.title + " was removed."
      );
      setPending(null);
    } catch {
      setError("Unable to save the change. Please try again.");
    } finally {
      setSaving(false);
    }
  }

  if (isLoading) return <p role="status">Loading account...</p>;
  if (!user?.isAdmin || status === "forbidden") {
    return (
      <p>
        {user ? "This page is only for admins." : "Log in to see this page."}
      </p>
    );
  }

  return (
    <main className="admin-disputes">
      <h1>{users ? "Users" : "Listings"}</h1>
      <AdminNavigation />
      {users && (
        <form
          className="moderation-search"
          role="search"
          onSubmit={(event) => {
            event.preventDefault();
            setQuery(search.trim());
            setRetry((value) => value + 1);
          }}
        >
          <input
            className="form-control"
            type="search"
            aria-label="Name or username"
            placeholder="Search by name or username"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
          />
          <button className="btn btn-dark" disabled={saving}>
            Search
          </button>
          {query && (
            <button
              className="btn btn-outline-dark"
              type="button"
              disabled={saving}
              onClick={() => {
                setSearch("");
                setQuery("");
              }}
            >
              Clear
            </button>
          )}
        </form>
      )}
      {status === "loading" && <p role="status">Loading {section}...</p>}
      {status === "failed" && (
        <div role="alert">
          Unable to load {section}.{" "}
          <button
            className="btn btn-outline-dark"
            onClick={() => setRetry(retry + 1)}
          >
            Retry
          </button>
        </div>
      )}
      {notice && <p role="status">{notice}</p>}
      {status === "ready" &&
        (rows.length === 0 ? (
          <p className="admin-disputes-muted">No {section} found.</p>
        ) : (
          <ul className="admin-disputes-list">
            {rows.map((row) => {
              const action = !users
                ? "Remove"
                : row.isBlocked
                  ? "Unblock"
                  : "Block";
              const name = users ? row.displayName : row.title;
              const label = users
                ? row.isAdmin
                  ? "Admin"
                  : row.isBlocked
                    ? "Blocked"
                    : "Active"
                : row.status;
              return (
                <li key={row.id} className="moderation-row">
                  <div className="moderation-info">
                    <Link to={"/" + section + "/" + row.id}>{name}</Link>
                    <span>{users ? "@" + row.username : row.creatorName}</span>
                  </div>
                  <span className="admin-dispute-status">{label}</span>
                  {!row.isAdmin && pending !== row.id && (
                    <button
                      className="btn btn-outline-dark"
                      disabled={saving}
                      onClick={() => {
                        setPending(row.id);
                        setNotice("");
                        setError("");
                      }}
                    >
                      {action}
                    </button>
                  )}
                  {pending === row.id && (
                    <div className="moderation-confirm">
                      <p>
                        {action} {users ? "@" + row.username : name}?{" "}
                        {!users
                          ? "Open offers will be declined. Existing orders will be kept."
                          : row.isBlocked
                            ? "They will be able to sign in again."
                            : "They will be signed out on all devices."}
                      </p>
                      {error && (
                        <p role="alert" className="text-danger">
                          {error}
                        </p>
                      )}
                      <button
                        className="btn btn-dark me-2"
                        disabled={saving}
                        onClick={() => confirmAction(row)}
                      >
                        Confirm {action.toLowerCase()}
                      </button>
                      <button
                        className="btn btn-outline-dark"
                        disabled={saving}
                        onClick={() => setPending(null)}
                      >
                        Cancel
                      </button>
                    </div>
                  )}
                </li>
              );
            })}
          </ul>
        ))}
    </main>
  );
}
