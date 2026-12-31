/** @jest-environment node */

describe("marketApi.getHistory insufficient_data handling", () => {
  const ORIGINAL_ENV = process.env;

  beforeEach(() => {
    jest.resetModules();
    process.env = { ...ORIGINAL_ENV, NEXT_PUBLIC_API_BASE_URL: "http://127.0.0.1:5280" };
  });

  afterEach(() => {
    process.env = ORIGINAL_ENV;
    jest.restoreAllMocks();
  });

  it("returns an empty delayed state for the exact captured 422 insufficient_data payload", async () => {
    // Exact captured payload from GET /api/market/history/AAPL?interval=1d&range=3mo
    const capturedBody = {
      status: "insufficient_data",
      reason: "insufficient_bars:0<20",
      quality: { isDegraded: true, reason: "insufficient_bars:0<20" },
      delayed: true,
      candles: [],
      attempts: [
        { provider: "yahoo-research", status: "insufficient_data", reason: "insufficient_bars:0<20" },
      ],
    };

    const err: any = new Error("Request failed with status code 422");
    err.status = 422;
    err.body = capturedBody;
    err.detail = capturedBody;

    const get = jest.fn().mockRejectedValue(err);

    jest.doMock("../../services/apiClient", () => ({
      __esModule: true,
      apiClient: { get, post: jest.fn(), put: jest.fn(), patch: jest.fn(), delete: jest.fn(), getBaseURL: () => "http://127.0.0.1:5280/api/v1" },
      ApiClientError: class ApiClientError extends Error { status: number; body: unknown; detail: unknown; code?: string; constructor(a: any) { super(a.message); this.status = a.status; this.body = a.body; this.detail = a.detail; this.code = a.code; } },
      getApiOrigin: () => "http://127.0.0.1:5280",
      API_PREFIX: "/api/v1",
    }));

    jest.doMock("../../services/authApi", () => ({
      __esModule: true,
      authApi: { getToken: () => "test" },
    }));

    await jest.isolateModulesAsync(async () => {
      const { marketApi } = await import("../../services/marketApi");
      const result = await marketApi.getHistory("AAPL", "1d", "3mo");
      expect(result).toEqual({
        status: "insufficient_data",
        candles: [],
        source: undefined,
        delayed: true,
        reason: "insufficient_bars:0<20",
      });
    });
  });
});
