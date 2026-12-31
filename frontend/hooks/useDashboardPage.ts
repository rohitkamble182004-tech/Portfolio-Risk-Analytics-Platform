import { useState, useEffect } from "react";
import { usePortfolioList, usePortfolioMutations } from "./usePortfolio";
import { safeNumber } from "../utils/dataAdapter";

export function useDashboardPage() {
  const { portfolios, isLoading, error, refresh } = usePortfolioList();
  const { deletePortfolio, isSubmitting } = usePortfolioMutations();

  // State for aggregated risk metrics
  const [aggregatedVaR, setAggregatedVaR] = useState<number | null>(null);
  const [aggregatedSharpe, setAggregatedSharpe] = useState<number | null>(null);
  const [isLoadingRisk, setIsLoadingRisk] = useState(false);

  // Safe calculations with null checks
  const totalValue = Array.isArray(portfolios)
    ? portfolios.reduce((s, p) => s + safeNumber(p.totalValue), 0)
    : 0;

  const avgReturn = Array.isArray(portfolios) && portfolios.length > 0
    ? portfolios.reduce((s, p) => s + safeNumber(p.totalGainLossPct), 0) / portfolios.length
    : 0;

  const totalPositions = Array.isArray(portfolios)
    ? portfolios.reduce((s, p) => s + (p.holdingCount || 0), 0)
    : 0;

  // Fetch risk metrics for each portfolio and aggregate
  useEffect(() => {
    const fetchRiskMetrics = async () => {
      if (!Array.isArray(portfolios) || portfolios.length === 0) {
        setAggregatedVaR(null);
        setAggregatedSharpe(null);
        return;
      }

      setIsLoadingRisk(true);
      try {
        let totalVarDollar = 0;
        let totalSharpe = 0;
        let sharpeCount = 0;

        for (const portfolio of portfolios) {
          const positions = portfolio.holdings?.map((h: any) => ({
            symbol: h.ticker,
            marketValue: safeNumber(h.marketValue),
          })) || [];

          if (positions.length === 0) continue;

          try {
            const { riskApi } = await import("../services/riskApi");
            const totalValue = positions.reduce((sum: number, p: any) => sum + safeNumber(p.marketValue), 0);
            const hasUnpriced = positions.some((p: any) => !(safeNumber(p.marketValue) > 0));
            if (totalValue <= 0 || hasUnpriced) continue; // holdings unpriced - risk not computed (expected)
            const weights = positions.map((p: any) => safeNumber(p.marketValue) / totalValue);
            const tickers = positions.map((p: any) => p.symbol);

            const metrics = await riskApi.getMetrics({
              portfolioId: portfolio.id,
              tickers,
              weights,
              lookback_days: 252,
              confidence_level: 0.95,
              time_horizon: 1,
              method: "historical",
              portfolio_value: totalValue,
            });

            let addedVar = false;
            if (metrics?.var?.varDollar != null && Number.isFinite(metrics.var.varDollar) && metrics.var.varDollar > 0) {
              totalVarDollar += safeNumber(metrics.var.varDollar);
              addedVar = true;
            }
            if (metrics?.sharpeRatio != null && Number.isFinite(metrics.sharpeRatio)) {
              totalSharpe += metrics.sharpeRatio;
              sharpeCount++;
            }

            // Fallback to authoritative M4 advanced engine when basic VaR is missing/zero
            if (!addedVar) {
              try {
                const { apiClient } = await import("../services/apiClient");
                const adv: any = await apiClient.post("/risk/advanced", {
                  portfolioId: portfolio.id,
                  window: "1Y",
                  frequency: "daily",
                  confidence: 0.95,
                  benchmark: "SPY",
                  baseCurrency: "USD",
                  riskFreeRate: 0.02,
                  horizonDays: 1,
                  missingDataPolicy: "REJECT",
                  monteCarloSeed: 42,
                  monteCarloPaths: 10000,
                  dataSource: "yfinance",
                  instruments: positions.map((p: any) => ({
                    symbol: p.symbol,
                    currency: "USD",
                    assetClass: "EQUITY",
                    frequency: "daily",
                    adjustmentType: "NONE",
                    prices: [],
                    timestamps: [],
                  })),
                });
                const varMetric = (adv?.metrics || []).find((m: any) => m.name === "var_historical_95" && m.status === "ok" && Number.isFinite(m.value));
                if (varMetric) {
                  totalVarDollar += Number(varMetric.value) * totalValue;
                  addedVar = true;
                }
                const sharpeMetric = (adv?.metrics || []).find((m: any) => m.name === "sharpe_ratio" && m.status === "ok" && Number.isFinite(m.value));
                if (sharpeMetric && !(metrics?.sharpeRatio != null && Number.isFinite(metrics.sharpeRatio))) {
                  totalSharpe += Number(sharpeMetric.value);
                  sharpeCount++;
                }
              } catch (advErr) {
                console.warn(`Advanced risk fallback failed for ${portfolio.name}:`, advErr);
              }
            }
          } catch (err) {
            const code = (err as any)?.body?.errorCode ?? (err as any)?.code;
            const detail = String((err as any)?.body?.detail ?? (err as any)?.detail ?? "");
            if ((err as any)?.status === 422 && (code === "insufficient_data" || /insufficient|price history/i.test(detail))) {
              // expected data gap (insufficient history) - not computed
            } else {
              console.warn(`Failed to fetch risk for ${portfolio.name}:`, err);
            }
          }
        }

        setAggregatedVaR(totalVarDollar > 0 ? totalVarDollar : null);
        setAggregatedSharpe(sharpeCount > 0 ? totalSharpe / sharpeCount : null);
      } catch (err) {
        console.error("Failed to aggregate risk metrics:", err);
      } finally {
        setIsLoadingRisk(false);
      }
    };

    fetchRiskMetrics();
  }, [portfolios]);

  const handleDelete = async (id: string) => {
    if (!confirm("Delete this portfolio?")) return;
    await deletePortfolio(id);
    refresh();
  };

  // Safe last updated date
  const lastUpdated = Array.isArray(portfolios) && portfolios.length > 0
    ? (() => {
        const dates = portfolios
          .map(p => p.updatedAt)
          .filter(d => d && d !== "—")
          .map(d => new Date(d).getTime())
          .filter(t => !isNaN(t));
        if (dates.length === 0) return "—";
        return new Date(Math.max(...dates)).toLocaleDateString();
      })()
    : "—";

  // Safe currency formatter
  const fmtCurrency = (value: number | null): string => {
    if (value === null || value === undefined || !Number.isFinite(value) || value === 0) {
      return "—";
    }
    return new Intl.NumberFormat("en-US", {
      style: "currency",
      currency: "USD",
      notation: "compact",
      maximumFractionDigits: 2,
    }).format(value);
  };

  return {
    portfolios,
    isLoading,
    error,
    refresh,
    isSubmitting,
    aggregatedVaR,
    aggregatedSharpe,
    isLoadingRisk,
    totalValue,
    avgReturn,
    totalPositions,
    handleDelete,
    lastUpdated,
    fmtCurrency,
  };
}