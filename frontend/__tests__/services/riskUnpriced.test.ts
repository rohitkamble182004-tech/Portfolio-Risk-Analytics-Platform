/** @jest-environment node */

describe("riskApi.getMetrics unpriced holdings", () => {
  beforeEach(() => { jest.resetModules(); });

  it("returns null (not-computed) when all weights are unpriced/zero instead of throwing", async () => {
    jest.doMock("../../services/apiClient", () => ({
      __esModule: true,
      apiClient: { post: jest.fn(), get: jest.fn() },
    }));

    await jest.isolateModulesAsync(async () => {
      const { riskApi } = await import("../../services/riskApi");
      const result = await riskApi.getMetrics({
        portfolioId: "p1",
        tickers: ["AAPL", "BTC-USD"],
        weights: [0, 0], // unpriced
        portfolio_value: 0,
      });
      expect(result).toBeNull();
    });
  });

  it("returns null (honest not-computed) for one priced + one unpriced holding (no throw, no 'add holdings')", async () => {
    const post = jest.fn();
    jest.doMock("../../services/apiClient", () => ({
      __esModule: true,
      apiClient: { post, get: jest.fn() },
    }));

    await jest.isolateModulesAsync(async () => {
      const { riskApi } = await import("../../services/riskApi");
      const result = await riskApi.getMetrics({
        portfolioId: "p1",
        tickers: ["BTC-USD", "AAPL"],
        weights: [1, 0], // BTC priced, AAPL unpriced
        portfolio_value: 25000,
      });
      expect(result).toBeNull();
      expect(post).not.toHaveBeenCalled(); // no risk call / no misleading subset
    });
  });
});
