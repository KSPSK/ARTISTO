import React, { Component } from "react";
import {
  Collapse,
  Navbar,
  NavbarBrand,
  NavbarToggler,
  NavItem,
  NavLink,
} from "reactstrap";
import { Link, NavLink as RouterNavLink, useMatch } from "react-router-dom";
import "./NavMenu.css";
import logo from "../images/artisto_logo.png";
import { NotificationsNavItem } from "./Notifications";
import { useAuth } from "../AuthContext";

function ExploreNavLink() {
  const catalog = useMatch("/artworklistings");
  const listing = useMatch("/listings/:id/*");
  const newListing = useMatch("/listings/new");
  const active = Boolean(catalog || (listing && !newListing));

  return (
    <NavLink
      tag={Link}
      className="text-dark"
      to="/artworklistings"
      aria-current={active ? "page" : undefined}
    >
      Explore art
    </NavLink>
  );
}

// Shown only to admins.
function AdminNavItem() {
  const { user } = useAuth();

  if (!user?.isAdmin) {
    return null;
  }

  return (
    <NavItem>
      <NavLink tag={RouterNavLink} className="text-dark" to="/admin/disputes">
        Admin
      </NavLink>
    </NavItem>
  );
}

export class NavMenu extends Component {
  static displayName = NavMenu.name;

  constructor(props) {
    super(props);
    this.toggleNavbar = this.toggleNavbar.bind(this);
    this.state = { collapsed: true };
  }

  toggleNavbar() {
    this.setState(({ collapsed }) => ({ collapsed: !collapsed }));
  }

  render() {
    return (
      <header>
        <Navbar
          className="navbar-expand-sm navbar-toggleable-sm ng-white border-bottom box-shadow mb-3"
          container
          light
        >
          <NavbarBrand tag={Link} to="/">
            <img src={logo} alt="ARTISTO" className="navbar-logo" />
          </NavbarBrand>

          <NavbarToggler onClick={this.toggleNavbar} className="mr-2" />

          <Collapse
            className="d-sm-inline-flex flex-sm-row-reverse"
            isOpen={!this.state.collapsed}
            navbar
          >
            <ul className="navbar-nav flex-grow">
              <NavItem>
                <NavLink tag={RouterNavLink} className="text-dark" to="/" end>
                  Home
                </NavLink>
              </NavItem>

              <NavItem>
                <ExploreNavLink />
              </NavItem>

              <NavItem>
                <NavLink
                  tag={RouterNavLink}
                  className="text-dark"
                  to="/favorites"
                >
                  My favorites
                </NavLink>
              </NavItem>

              <NavItem>
                <NavLink
                  tag={RouterNavLink}
                  className="text-dark"
                  to="/listings/new"
                >
                  Sell your art
                </NavLink>
              </NavItem>

              <NavItem>
                <NavLink tag={RouterNavLink} className="text-dark" to="/orders">
                  My orders
                </NavLink>
              </NavItem>

              <NavItem>
                <NavLink tag={RouterNavLink} className="text-dark" to="/offers">
                  My offers
                </NavLink>
              </NavItem>

              <NavItem>
                <NavLink
                  tag={RouterNavLink}
                  className="text-dark"
                  to="/messages"
                >
                  Messages
                </NavLink>
              </NavItem>

              <NotificationsNavItem />
              <AdminNavItem />
              <NavItem>
                <NavLink
                  tag={RouterNavLink}
                  className="text-dark"
                  to="/account"
                >
                  Account
                </NavLink>
              </NavItem>
            </ul>
          </Collapse>
        </Navbar>
      </header>
    );
  }
}
