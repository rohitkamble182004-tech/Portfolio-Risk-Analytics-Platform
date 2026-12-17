import { useCallback, useState } from "react";
import { advancedRiskApi } from "../services/advancedRiskApi";
import type { AdvancedRiskResponse } from "../types/advancedRisk";
import type { Holding } from "../types/portfolio";

interface Args {
  portfolioId: string | null;
  holdings: Holding[];
  baseCurrency?: string;
  benchmark?: string;
}

export function useAdvancedRisk({ portfolioId, holdings, baseCurrency, benchmark }: Args) {
  const [data, setData] = useState<AdvancedRiskResponse | null>(null);
  const [isLoading, setIsLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const run = useCallback(async () => {
    if (!portfolioId || holdings.length === 0) {
      setData(null);
      setError(null);
      return;
    }
    setIsLoading(true);
    setError(null);
    try {
      // Build a deterministic synthetic price series from holding data is NOT allowed (no mock data).
      // We send holdings as instruments with no fabricated prices only if real series exist.
      // The backend/engine requires prices; so we request via API using stored prices path when available.
      // For now we send instrument metadata and let the API return a structured error if prices are missing.
      const instruments = holdings.map((h) => ({
        symbol: h.ticker,
        currency: h.currency || baseCurrency || "USD",
        assetClass: (h.asset_Class || "equity").toUpperCase(),
        frequency: "daily",
        adjustmentType: "NONE",
        prices: [] as number[],
        timestamps: [] as string[],
      }));
      const res = await advancedRiskApi.calculate({
        portfolioId,
        window: "1Y",
        frequency: "daily",
        confidence: 0.95,
        benchmark: benchmark || "SPY",
        baseCurrency: baseCurrency || "USD",
        riskFreeRate: 0.02,
        horizonDays: 1,
        missingDataPolicy: "REJECT",
        monteCarloSeed: 42,
        monteCarloPaths: 10000,
        dataSource: "yfinance",
        instruments,
      });
      setData(res);
    } catch (e: any) {
      setError(e?.message || "Failed to calculate advanced risk metrics");
      setData(null);
    } finally {
      setIsLoading(false);
    }
  }, [portfolioId, holdings, baseCurrency, benchmark]);

  return { data, isLoading, error, run };
}
