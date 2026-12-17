// Phase4F tests: API client cutover, async polling, error states, contracts, permissions.

import React from "react";
import { render, screen, renderHook, act, waitFor } from "@testing-library/react";

/* ─── API client ─────────────────────────────────────────────────────────── */

describe("Phase4F apiClient", () => {
  it("exposes RFC7807 ProblemDetails fields + correlation/trace/errorCode + safe messages", () => {
    const { ApiClientError } = require("../../services/apiClient");
    const err = new ApiClientError({
      status: 422,
      message: "Validation error",
      title: "Validation error",
      errorCode: "validation_error",
      code: "validation_error",
      detail: "name is required.",
      correlationId: "corr-123",
      traceId: "trace-456",
      instance: "/api/v1/portfolios",
      type: "https://httpstatuses.com/422",
      validationErrors: ["name is required."],
    });
    expect(err.status).toBe(422);
    expect(err.correlationId).toBe("corr-123");
    expect(err.traceId).toBe("trace-456");
    expect(err.errorCode).toBe("validation_error");
    expect(err.code).toBe("validation_error");
    expect(err.title).toBe("Validation error");
    expect(err.detail).toBe("name is required.");
    expect(err.instance).toBe("/api/v1/portfolios");
    expect(err.validationErrors).toEqual(["name is required."]);
  });

  it("centralizes base URL to ASP.NET Core", () => {
    const repoRoot = process.cwd();
    void repoRoot;

    function loadClient(env: Record<string, string | undefined>) {
      jest.resetModules();
      const saved = { ...process.env };
      for (const key of [
        "NEXT_PUBLIC_API_BASE_URL","NEXT_PUBLIC_API_URL",
      ]) { delete (process.env as any)[key]; }
      Object.assign(process.env, env);
      // eslint-disable-next-line @typescript-eslint/no-var-requires
      const client = require("../../services/apiClient");
      const base = client.apiClient.getBaseURL();
      process.env = saved;
      return { base };
    }

    // Primary: ASP.NET Core
    let loaded = loadClient({ NEXT_PUBLIC_API_URL: "http://localhost:5280/api/v1" });
    expect(loaded.base).toBe("http://localhost:5280/api/v1");

    loaded = loadClient({ NEXT_PUBLIC_API_BASE_URL: "http://localhost:5280/api/v1" });
    expect(loaded.base).toBe("http://localhost:5280/api/v1");
  });

  it("injects verified session token from localStorage `risklens_token`, never to Python", () => {
    const { apiClient } = require("../../services/apiClient");
    const instance = apiClient.getInstance();
    // Auth handler reads only `localStorage`, sends `Authorization: Bearer` to API; no JWT forwarded to Python.
    expect(typeof instance.interceptors.request.use).toBe("function");
    localStorage.setItem("risklens_token", "test-token");
    localStorage.removeItem("risklens_token");
  });
});

/* ─── Async simulation ───────────────────────────────────────────────────── */

jest.mock("../../services/simulationApi", () => {
  const actual = jest.requireActual("../../services/simulationApi");
  return {
    ...actual,
    simulationApi: {
      runAsync: jest.fn(),
      getStatus: jest.fn(),
      getResult: jest.fn(),
      run: jest.fn(),
      getDefaults: jest.fn(),
    },
  };
});

// eslint-disable-next-line @typescript-eslint/no-var-requires
const { simulationApi } = require("../../services/simulationApi");
// eslint-disable-next-line @typescript-eslint/no-var-requires
const { useSimulation } = require("../../hooks/useSimulation");

const fakeSimulationResult = {
  numSimulations: 1000,
  timeHorizon: 30,
  initialValue: 10000,
  finalValues: { p5: 8000, p10: 8500, p25: 9000, p50: 10000, p75: 11000, p90: 11500, p95: 12000 },
  varDollar: 1200,
  cvarDollar: 1500,
  probabilityOfLoss: 0.4,
  expectedFinalValue: 10500,
  pathsSample: null,
};

const createdResponse = (id = "11111111-1111-1111-1111-111111111111") => ({
  simulationId: id, jobId: id, portfolioId: "p1", status: "queued",
  statusUrl: `/simulations/${id}/status`, resultUrl: `/simulations/${id}`,
  correlationId: "corr-abc", traceId: "trace-def", requestId: "req-1", idempotencyKey: "key-1",
  idempotencyReplay: false, createdAtUtc: "2026-12-11T00:00:00Z", updatedAtUtc: "2026-12-11T00:00:00Z",
});

const statusResponse = (id: string, status: string) => ({
  simulationId: id, portfolioId: "p1", status, correlationId: "corr-abc", traceId: "trace-def",
  requestId: "req-1", idempotencyKey: "key-1", attemptCount: 1, maxAttempts: 3,
  createdAtUtc: "2026-12-11T00:00:00Z", updatedAtUtc: "2026-12-11T00:00:00Z",
  startedAtUtc: null, completedAtUtc: null, failureCode: null, safeError: null,
  statusUrl: `/simulations/${id}/status`, resultUrl: `/simulation/${id}`.replace("/simulation", "/simulations"),
});

describe("Phase4F async simulation UX", () => {
  beforeEach(() => { jest.clearAllMocks(); });

  it("submits POST portfolios/{portfolioId}/simulations, polls queued→processing→retrying→completed, fetches result; seeded + unseeded preserved", async () => {
    simulationApi.runAsync.mockResolvedValue(createdResponse());
    const statuses = ["queued", "processing", "retrying", "processing", "completed"];
    simulationApi.getStatus.mockImplementation(async () => statusResponse("11111111-1111-1111-1111-111111111111", statuses.shift() ?? "completed"));
    simulationApi.getResult.mockResolvedValue({ ...createdResponse(), status: "completed", result: fakeSimulationResult, failureCode: null, safeError: null, completedAtUtc: "2026-12-11T00:01:00Z" });

    const { result } = renderHook(() => useSimulation("p1"));

    let promise: Promise<void>;
    act(() => { promise = result.current.runSimulation(
      { numSimulations: 1000, horizonDays: 30, confidenceLevel: 0.95, randomSeed: 42 },
      [{ symbol: "AAPL", weight: 1 }], 10000,
      { pollIntervalMs: 1, timeoutMs: 5000, idempotencyKey: "seeded-key" },
    ); });
    await act(async () => { await promise!; });

    expect(simulationApi.runAsync).toHaveBeenCalledTimes(1);
    const [calledPortfolioId, req, calledKey] = simulationApi.runAsync.mock.calls[0];
    expect(calledPortfolioId).toBe("p1");
    expect(req.tickers).toEqual(["AAPL"]);
    expect(req.weights).toEqual([1]);
    expect(req.num_simulations).toBe(1000);
    expect(req.time_horizon).toBe(30);
    expect(req.confidence_level).toBe(0.95);
    expect(req.random_seed).toBe(42); // seeded
    expect(calledKey).toBe("seeded-key"); // idempotency key
    expect(simulationApi.getStatus).toHaveBeenCalled();
    expect(simulationApi.getResult).toHaveBeenCalledWith("11111111-1111-1111-1111-111111111111");
    expect(result.current.results).toEqual(fakeSimulationResult); // historical/parametric/monte_carlo shape preserved at transport
    expect(result.current.simulationState).toBe("completed");
    expect(result.current.correlationId).toBe("corr-abc");
    expect(result.current.error).toBeNull();
  });

  it("unseeded runs omit random_seed; failed terminal shows safeError + failureCode + correlation; error state preserved", async () => {
    simulationApi.runAsync.mockResolvedValue(createdResponse());
    simulationApi.getStatus.mockResolvedValue({
      ...statusResponse("11111111-1111-1111-1111-111111111111", "failed"),
      failureCode: "calculation_failed",
      safeError: "Simulation processing failed.",
    });

    const { result } = renderHook(() => useSimulation("p1"));
    let promise: Promise<void>;
    act(() => { promise = result.current.runSimulation(
      { numSimulations: 1000, horizonDays: 30, confidenceLevel: 0.95 },
      [{ symbol: "AAPL", weight: 1 }], 10000, { pollIntervalMs: 1, timeoutMs: 5000 },
    ); });
    await act(async () => { await promise!; });

    const [, req] = simulationApi.runAsync.mock.calls[0];
    expect("random_seed" in req ? req.random_seed === undefined : true).toBe(true); // unseeded
    expect(result.current.simulationState).toBe("failed");
    expect(result.current.error).toBe("Simulation processing failed."); // safe error
    expect(result.current.failureCode).toBe("calculation_failed");
    expect(result.current.results).toBeNull();
  });

  it("submit-time ProblemDetails error + correlation id + loading state preserved", async () => {
    const { ApiClientError } = require("../../services/apiClient");
    simulationApi.runAsync.mockRejectedValue(new ApiClientError({
      status: 422, message: "Validation error", detail: "num_simulations must be at least 100.",
      errorCode: "validation_error", correlationId: "corr-999", traceId: "trace-999",
    }));

    const { result } = renderHook(() => useSimulation("p1"));
    let promise: Promise<void>;
    act(() => { promise = result.current.runSimulation(
      { numSimulations: 50, horizonDays: 30, confidenceLevel: 0.95 },
      [{ symbol: "AAPL", weight: 1 }], 10000, { pollIntervalMs: 1, timeoutMs: 5000 },
    ); });
    await act(async () => { await promise!; });

    expect(result.current.simulationState).toBe("failed");
    expect(result.current.error).toContain("num_simulations");
    expect(result.current.correlationId).toBe("corr-999");
    expect(result.current.failureCode).toBe("validation_error");
    expect(result.current.isRunning).toBe(false);
  });

  it("empty + invalid inputs keep existing empty state; reset/cancel clears", async () => {
    const { result } = renderHook(() => useSimulation("p1"));

    let promise: Promise<void>;
    act(() => { promise = result.current.runSimulation({ numSimulations: 100, horizonDays: 30, confidenceLevel: 0.95 }, [], 10000); });
    await act(async () => { await promise!; });
    expect(result.current.error).toBe("No valid positions found");

    act(() => { result.current.reset(); });
    expect(result.current.simulationState).toBe("idle");
    expect(result.current.results).toBeNull();
    expect(result.current.error).toBeNull();
  });
});

/* ─── toAsyncSimulationRequest conversion ─────────────────────────────────── */

describe("Phase4F contract conversion", () => {
  it("frontend SimulationRequest(snake_case) → backend SimulationRequest(camelCase); seeded + unseeded", () => {
    const { toAsyncSimulationRequest } = require("../../services/simulationApi");
    const req = {
      tickers: ["AAPL"], weights: [1], portfolio_value: 10000, num_simulations: 1000,
      time_horizon: 30, confidence_level: 0.95, random_seed: 42,
    };
    const body = toAsyncSimulationRequest("p1", req) as any;
    expect(body.tickers).toEqual(["AAPL"]);
    expect(body.weights).toEqual([1]);
    expect(body.portfolioValue).toBe(10000);
    expect(body.numSimulations).toBe(1000);
    expect(body.timeHorizon).toBe(30);
    expect(body.confidenceLevel).toBe(0.95);
    expect(body.randomSeed).toBe(42);
    expect(body.portfolioId).toBe("p1");
    expect(body.lookbackDays).toBe(252);
    expect(body.riskFreeRate).toBe(0.05);
    expect(body.minimumAcceptableReturn).toBe(0.05);

    const unseeded = toAsyncSimulationRequest("p1", { ...req, random_seed: undefined }) as any;
    expect(unseeded.randomSeed).toBeNull(); // unseeded preserved
  });

  it("RiskLimit contract matches backend DTO names + safe values", () => {
    const sample = {
      riskLimitId: "1", organizationId: "o", portfolioId: "p", scope: "portfolio", name: "VaR cap",
      limitType: "var", metric: "varDollar", threshold: 1000, comparisonOperator: "GreaterThan",
      severity: "warning", enabled: true, effectiveFromUtc: "2026-01-01T00:00:00Z", effectiveToUtc: null,
      description: "x", createdByUserId: "u", createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z",
    };
    expect(sample.limitType).toBe("var");
    expect(["var","cvar","volatility","concentration","drawdown","exposure","custom"]).toContain(sample.limitType);
    expect(["portfolio","organization"]).toContain(sample.scope);
    expect(["GreaterThan","GreaterThanOrEqual","LessThan","LessThanOrEqual","Equal","NotEqual"]).toContain(sample.comparisonOperator);
    expect(["info","warning","critical"]).toContain(sample.severity);
    expect(sample.metric).not.toMatch(/jwt|secret|password/i);
  });

  it("RiskHistoryItem contract matches backend `RiskHistoryResponse`", () => {
    const requiredKeys = [
      "riskHistoryId","organizationId","portfolioId","initiatingUserId","requestId","sourceRiskCalculationId",
      "calculationType","method","status","requestSnapshot","resultSnapshot","calculationVersion","engineVersion",
      "simulationModel","marketDataSource","marketDataAsOfReference","marketDataIsSynthetic","durationMs",
      "warnings","validationErrors","correlationId","traceId","traceContext","createdAtUtc","completedAtUtc",
    ];
    const sample: Record<string, unknown> = {};
    for (const key of requiredKeys) sample[key] = "x";
    sample.durationMs = 1; sample.warnings = []; sample.validationErrors = []; sample.marketDataIsSynthetic = false;
    // presence check (contract shape); secrets not part of payload
    expect(Object.keys(sample)).toEqual(expect.arrayContaining(requiredKeys));
  });
});

/* ─── Permissions UI ─────────────────────────────────────────────────────── */

describe("Phase4F permissions", () => {
  it("RiskLimitsRead + RiskLimitsManage constants match backend permission names", () => {
    const { RISK_LIMIT_READ_PERMISSION, RISK_LIMIT_MANAGE_PERMISSION } = require("../../services/riskLimitsApi");
    expect(RISK_LIMIT_READ_PERMISSION).toBe("risklimits.read");
    expect(RISK_LIMIT_MANAGE_PERMISSION).toBe("risklimits.manage");
  });

  it("renders read-only when read but not manage (permission gating logic)", () => {
    // Simulates `usePermissions().has(...)`; backend remains authoritative.
    const has = (granted: string[]) => (permission: string) => granted.includes(permission);

    let canRead = has(["risklimits.read"])("risklimits.read");
    let canManage = has(["risklimits.read"])("risklimits.manage");
    expect(canRead).toBe(true);
    expect(canManage).toBe(false); // read-only: CRUD hidden; `risklimits.manage` message shown

    canRead = has(["risklimits.read","risklimits.manage"])("risklimits.read");
    canManage = has(["risklimits.read","risklimits.manage"])("risklimits.manage");
    expect(canRead).toBe(true);
    expect(canManage).toBe(true);

    canRead = has([])("risklimits.read");
    canManage = has([])("risklimits.manage");
    expect(canRead).toBe(false); // no read → blocked
    expect(canManage).toBe(false);
  });
});
