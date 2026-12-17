// Frontend registration flow tests — no live backend required.
// Run: npx jest __tests__/register.test.tsx __tests__/login.test.tsx

import React from "react";
import { render, screen } from "@testing-library/react";

jest.mock("next/router", () => {
  const replace = jest.fn();
  const push = jest.fn();
  return {
    __esModule: true,
    default: { replace, push, pathname: "/register" },
    useRouter: () => ({ replace, push, pathname: "/register" }),
  };
});

import RegisterPage from "../pages/register";
import { authApi, type RegistrationStatus } from "../services/authApi";

let statusMock: jest.SpyInstance<Promise<RegistrationStatus>>;

function mockStatus(value: RegistrationStatus) {
  statusMock.mockResolvedValue(value);
}

describe("registration flow", () => {
  beforeEach(() => {
    localStorage.clear();
    jest.clearAllMocks();
    statusMock = jest.spyOn(authApi, "registrationStatus");
  });

  afterEach(() => {
    jest.restoreAllMocks();
  });

  it("renders RegisterPage", async () => {
    mockStatus({ registrationOpen: false, inviteRequired: false });
    render(<RegisterPage />);
    expect(await screen.findByRole("heading", { name: /Registration/i })).toBeInTheDocument();
  });

  it("closed state shows the closed message and a link to /login", async () => {
    mockStatus({ registrationOpen: false, inviteRequired: false });
    render(<RegisterPage />);

    expect(await screen.findByText(/registration is currently closed/i)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /back to sign in/i })).toHaveAttribute("href", "/login");
  });

  it("first-user state renders the owner form", async () => {
    mockStatus({ registrationOpen: true, inviteRequired: false });
    render(<RegisterPage />);

    expect(await screen.findByRole("heading", { name: /create owner account/i })).toBeInTheDocument();
    expect(screen.getByLabelText(/confirm password/i)).toBeInTheDocument();
    expect(screen.queryByLabelText(/invite token/i)).not.toBeInTheDocument();
  });

  it("shows an error and a Retry button when the status fetch rejects", async () => {
    statusMock.mockRejectedValue(new Error("network down"));
    render(<RegisterPage />);

    expect(await screen.findByText(/unable to check registration status\. retry\./i)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /^retry$/i })).toBeInTheDocument();
    expect(screen.queryByText(/checking registration availability/i)).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/email/i)).not.toBeInTheDocument();
  });

  it("Retry re-runs the status fetch and renders the resolved state", async () => {
    statusMock
      .mockRejectedValueOnce(new Error("network down"))
      .mockResolvedValue({ registrationOpen: false, inviteRequired: false });
    render(<RegisterPage />);

    expect(await screen.findByText(/unable to check registration status/i)).toBeInTheDocument();
    screen.getByRole("button", { name: /^retry$/i }).click();

    expect(await screen.findByText(/registration is currently closed/i)).toBeInTheDocument();
    expect(statusMock).toHaveBeenCalledTimes(2);
  });

  it("invite state renders the invite token field", async () => {
    mockStatus({ registrationOpen: true, inviteRequired: true });
    render(<RegisterPage />);

    expect(await screen.findByLabelText(/invite token/i)).toBeInTheDocument();
    expect(screen.queryByLabelText(/confirm password/i)).not.toBeInTheDocument();
  });
});
