import React from "react";
import { createRoot } from "react-dom/client";
import { MemoryRouter } from "react-router-dom";
import App from "./App";
import { AuthProvider } from "./AuthContext";
import { jsonResponse } from "./testUtils";

it("renders without crashing", async () => {
  // No server runs in tests, so every request answers "not logged in".
  global.fetch = jest.fn(() => jsonResponse(null, 401));
  const div = document.createElement("div");
  const root = createRoot(div);
  root.render(
    <MemoryRouter>
      <AuthProvider>
        <App />
      </AuthProvider>
    </MemoryRouter>
  );
  await new Promise((resolve) => setTimeout(resolve, 1000));
});
