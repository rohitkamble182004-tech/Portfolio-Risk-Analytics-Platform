// frontend/pages/register.tsx — first-owner and invite-based registration.

import React, { useEffect, useState } from "react";
import type { NextPage } from "next";
import Head from "next/head";
import Link from "next/link";
import { useRouter } from "next/router";
import { authApi, RegistrationStatus } from "../services/authApi";
import { ApiClientError } from "../services/apiClient";

type RegistrationMode = "owner" | "invite" | "closed";

const RegisterPage: NextPage = () => {
  const router = useRouter();
  const [mode, setMode] = useState<RegistrationMode | null>(null);
  const [status, setStatus] = useState<RegistrationStatus | null>(null);
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [inviteToken, setInviteToken] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [statusError, setStatusError] = useState(false);
  const [isLoading, setIsLoading] = useState(true);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [reloadKey, setReloadKey] = useState(0);

  useEffect(() => {
    let active = true;
    setError(null);
    setStatusError(false);
    setIsLoading(true);

    authApi
      .registrationStatus()
      .then((result) => {
        if (!active) return;
        setStatus(result);
        setStatusError(false);
        setMode(result.inviteRequired ? "invite" : result.registrationOpen ? "owner" : "closed");
      })
      .catch(() => {
        if (!active) return;
        setMode(null);
        setStatusError(true);
      })
      .finally(() => {
        if (active) setIsLoading(false);
      });

    return () => {
      active = false;
    };
  }, [reloadKey]);

  const handleSubmit = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);

    if (!mode || mode === "closed") return;
    if (mode === "owner" && password !== confirmPassword) {
      setError("Passwords do not match.");
      return;
    }

    setIsSubmitting(true);
    try {
      const session = await authApi.register(
        mode === "invite"
          ? { email: email.trim(), password, inviteToken: inviteToken.trim() }
          : { email: email.trim(), password }
      );
      authApi.storeToken(session.accessToken);
      await router.replace("/");
    } catch (err) {
      const apiError = err as ApiClientError;
      setError(apiError?.message || "Registration failed.");
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <>
      <Head>
        <title>Create account — RiskLens</title>
      </Head>
      <div
        style={{
          minHeight: "100vh",
          display: "flex",
          alignItems: "center",
          justifyContent: "center",
          padding: 24,
          background: "var(--bg-app)",
        }}
      >
        <div
          className="card card--elevated"
          style={{ width: "100%", maxWidth: 400, display: "flex", flexDirection: "column", gap: 14 }}
        >
          <div>
            <h1 style={{ fontFamily: "var(--font-display)", fontSize: "1.3rem", margin: 0 }}>
              {mode === "owner" ? "Create owner account" : mode === "invite" ? "Create account" : "Registration"}
            </h1>
            <p style={{ color: "var(--text-secondary)", fontSize: "0.85rem", marginTop: 6, marginBottom: 0 }}>
              RiskLens — portfolio risk dashboard
            </p>
          </div>

          {error && (
            <div className="alert alert-error" role="alert" style={{ margin: 0 }}>
              {error}
            </div>
          )}

          {isLoading && (
            <p style={{ color: "var(--text-secondary)", fontSize: "0.85rem", margin: 0 }}>
              Checking registration availability…
            </p>
          )}

          {!isLoading && statusError && (
            <div className="alert alert-error" role="alert" style={{ margin: 0, display: "flex", flexDirection: "column", gap: 10 }}>
              <p style={{ margin: 0, fontSize: "0.9rem" }}>Unable to check registration status. Retry.</p>
              <button
                type="button"
                className="btn btn-primary"
                onClick={() => setReloadKey((key) => key + 1)}
              >
                Retry
              </button>
            </div>
          )}

          {!isLoading && !statusError && mode === "closed" && (
            <div style={{ display: "flex", flexDirection: "column", gap: 12 }}>
              <p style={{ margin: 0, fontSize: "0.9rem" }}>
                Registration is currently closed. Ask an organization owner for an invitation.
              </p>
              <Link href="/login" className="btn btn-primary" style={{ textAlign: "center" }}>
                Back to sign in
              </Link>
            </div>
          )}

          {!isLoading && !statusError && mode !== null && mode !== "closed" && (
            <form onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: 14 }} noValidate>
              {mode === "owner" && (
                <div style={{ color: "var(--text-secondary)", fontSize: "0.82rem", margin: 0 }}>
                  Create your workspace
                  <br />
                  You&apos;ll be the owner of a new workspace with your own portfolios.
                </div>
              )}

              {mode === "invite" && (
                <p style={{ color: "var(--text-secondary)", fontSize: "0.82rem", margin: 0 }}>
                  An organization owner must issue the invite token before you can register.
                </p>
              )}

              <div className="form-group">
                <label className="form-label" htmlFor="email">
                  Email
                </label>
                <input
                  id="email"
                  className="form-input"
                  type="email"
                  autoComplete="username"
                  value={email}
                  onChange={(event) => setEmail(event.target.value)}
                  required
                  autoFocus
                />
              </div>

              <div className="form-group">
                <label className="form-label" htmlFor="password">
                  Password
                </label>
                <input
                  id="password"
                  className="form-input"
                  type="password"
                  autoComplete="new-password"
                  value={password}
                  onChange={(event) => setPassword(event.target.value)}
                  required
                  minLength={12}
                />
              </div>

              {mode === "owner" && (
                <div className="form-group">
                  <label className="form-label" htmlFor="confirm-password">
                    Confirm password
                  </label>
                  <input
                    id="confirm-password"
                    className="form-input"
                    type="password"
                    autoComplete="new-password"
                    value={confirmPassword}
                    onChange={(event) => setConfirmPassword(event.target.value)}
                    required
                    minLength={12}
                  />
                </div>
              )}

              {mode === "invite" && (
                <div className="form-group">
                  <label className="form-label" htmlFor="invite-token">
                    Invite token
                  </label>
                  <input
                    id="invite-token"
                    className="form-input"
                    type="text"
                    autoComplete="off"
                    value={inviteToken}
                    onChange={(event) => setInviteToken(event.target.value)}
                    required
                  />
                </div>
              )}

              <button className="btn btn-primary" type="submit" disabled={isSubmitting}>
                {isSubmitting
                  ? mode === "owner"
                    ? "Creating owner account…"
                    : "Creating account…"
                  : mode === "owner"
                    ? "Create owner account"
                    : "Create account"}
              </button>
            </form>
          )}

          <p style={{ color: "var(--text-secondary)", fontSize: "0.82rem", margin: 0, textAlign: "center" }}>
            Already have an account? <Link href="/login">Sign in</Link>
          </p>
        </div>
      </div>
    </>
  );
};

export default RegisterPage;
