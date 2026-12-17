// frontend/pages/login.tsx — minimal local sign-in flow.

import React, { useEffect, useState } from "react";
import type { NextPage } from "next";
import Head from "next/head";
import { useRouter } from "next/router";
import { authApi } from "../services/authApi";
import { ApiClientError } from "../services/apiClient";

const LoginPage: NextPage = () => {
  const router = useRouter();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  // Already signed in? Go straight to the dashboard.
  useEffect(() => {
    if (authApi.isAuthenticated()) {
      void router.replace("/");
    }
  }, [router]);

  const handleSubmit = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);
    setIsSubmitting(true);
    try {
      const session = await authApi.login(email.trim(), password);
      authApi.storeToken(session.accessToken);
      await router.replace("/");
    } catch (err) {
      const apiError = err as ApiClientError;
      setError(apiError?.message || "Sign-in failed.");
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <>
      <Head>
        <title>Sign in — RiskLens</title>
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
        <form
          onSubmit={handleSubmit}
          className="card card--elevated"
          style={{ width: "100%", maxWidth: 380, display: "flex", flexDirection: "column", gap: 14 }}
          noValidate
        >
          <div>
            <h1 style={{ fontFamily: "var(--font-display)", fontSize: "1.3rem", margin: 0 }}>
              Sign in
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
              autoComplete="current-password"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
              required
            />
          </div>

          <button className="btn btn-primary" type="submit" disabled={isSubmitting}>
            {isSubmitting ? "Signing in…" : "Sign in"}
          </button>
        </form>
      </div>
    </>
  );
};

export default LoginPage;
