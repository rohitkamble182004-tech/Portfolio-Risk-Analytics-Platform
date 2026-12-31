import { overlayLiveValuation } from "../../hooks/usePortfolio";

describe("overlayLiveValuation", () => {
  it("overlays live market value for a BTC holding (single source of truth)", () => {
    const base = {
      totalValue: 0,
      totalCost: 25000,
      totalGainLoss: -25000,
      totalGainLossPct: -100,
    };
    const valuation = {
      valuation: {
        marketValue: 25502.195, // 0.5 * live BTC-USD price
        freshness: "live",
        quoteAsset: "USDT",
        delayed: false,
      },
    };

    const out = overlayLiveValuation(base, valuation);
    expect(out.totalValue).toBe(25502.195);
    expect(out.totalGainLoss).toBeCloseTo(502.195, 3);
    expect(out.totalGainLossPct).toBeCloseTo(2.00878, 4);
  });

  it("keeps stored value when valuation is unknown/unpriced", () => {
    const base = { totalValue: 0, totalCost: 25000, totalGainLoss: -25000, totalGainLossPct: -100 };
    const out = overlayLiveValuation(base, { valuation: { marketValue: null, freshness: "unknown" } });
    expect(out.totalValue).toBe(0);
    expect(out.totalGainLoss).toBe(-25000);
  });
});
