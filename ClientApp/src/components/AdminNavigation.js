import React from "react";
import { NavLink } from "react-router-dom";
import "./AdminModeration.css";

export default function AdminNavigation() {
  return (
    <nav className="admin-navigation" aria-label="Administration">
      <NavLink to="/admin/users">Users</NavLink>
      <NavLink to="/admin/listings">Listings</NavLink>
      <NavLink to="/admin/disputes">Disputes</NavLink>
    </nav>
  );
}
