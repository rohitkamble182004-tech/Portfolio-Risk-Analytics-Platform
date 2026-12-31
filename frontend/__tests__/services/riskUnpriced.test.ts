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
});
