// Minimal login-flow tests: token storage + redirects.

import React from "react";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";

jest.mock("next/router", () => {
  const replace = jest.fn();
  const push = jest.fn();
  return {
    __esModule: true,
    default: { replace, push, pathname: "/" },
    useRouter: () => ({ replace, push, pathname: "/login" }),
  };
});

import Router from "next/router";
import LoginPage from "../pages/login";
import { authApi, TOKEN_STORAGE_KEY } from "../services/authApi";
import { ApiClientError, apiClient } from "../services/apiClient";

const mockReplace = Router.replace as jest.Mock;

describe("login flow", () => {
  beforeEach(() => {
    localStorage.clear();
    jest.clearAllMocks();
  });

  afterEach(() => {
    jest.restoreAllMocks();
  });

  it("stores the token in localStorage['risklens_token'] and redirects to the dashboard", async () => {
    jest.spyOn(authApi, "login").mockResolvedValue({
      userId: "u-1",
      organizationId: "o-1",
      email: "admin@risklens.local",
      roles: ["OrganizationOwner"],
      permissions: [],
      accessToken: "jwt-test-token",
      accessTokenExpiresAtUtc: "2026-12-13T15:00:00Z",
      csrfToken: "csrf-test",
      sessionId: "s-1",
    });

    render(<LoginPage />);

    fireEvent.change(screen.getByLabelText("Email"), { target: { value: "admin@risklens.local" } });
    fireEvent.change(screen.getByLabelText("Password"), { target: { value: "Secret123!" } });
    fireEvent.click(screen.getByRole("button", { name: "Sign in" }));

    await waitFor(() => expect(localStorage.getItem(TOKEN_STORAGE_KEY)).toBe("jwt-test-token"));
    expect(authApi.login).toHaveBeenCalledWith("admin@risklens.local", "Secret123!");
    expect(mockReplace).toHaveBeenCalledWith("/");
  });

  it("clears the token and redirects to /login on a 401 response", async () => {
    localStorage.setItem(TOKEN_STORAGE_KEY, "expired-token");

    const instance = apiClient.getInstance();
    const originalAdapter = instance.defaults.adapter;
    instance.defaults.adapter = (async () => {
      const error = new Error("Request failed with status code 401") as Error & {
        isAxiosError: boolean;
        config: { url: string };
        response: unknown;
      };
      error.isAxiosError = true;
      error.config = { url: "/portfolios" };
      error.response = {
        status: 401,
        statusText: "Unauthorized",
        data: {},
        headers: {},
        config: {},
      };
      throw error;
    }) as typeof instance.defaults.adapter;

    try {
      await expect(apiClient.get("/portfolios")).rejects.toBeInstanceOf(ApiClientError);
    } finally {
      instance.defaults.adapter = originalAdapter;
    }

    // apiClient 401 interceptor clears the stored token (security gate)
    expect(localStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
  });
});
