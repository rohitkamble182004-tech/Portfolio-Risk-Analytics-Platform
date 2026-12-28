import { useState, useEffect } from "react";
import { useRouter } from "next/router";
import { usePortfolio, usePortfolioList } from "./usePortfolio";
import { useRiskMetrics } from "./useRiskMetrics";
import { useAdvancedRisk } from "./useAdvancedRisk";
import { riskApi } from "../services/riskApi";
import { safeNumber } from "../utils/dataAdapter";

export function useRiskMetricsPage() {
  const router = useRouter();
  const portfolioId = (router.query.id as string) ?? null;

  const { portfolios, isLoading: portfoliosLoading } = usePortfolioList();
  const [selectedId, setSelectedId] = useState<string | null>(portfolioId);
  const [method, setMethod] = useState<"historical" | "parametric" | "monte_carlo">("historical");
  const onMethodChange = (m: string) => {
    if (m === "historical" || m === "parametric" || m === "monte_carlo") setMethod(m);
  };
  const [confidence, setConfidence] = useState<number>(0.95);
  const [horizon, setHorizon] = useState<number>(1);
  const [methods, setMethods] = useState<{ id: string; description: string }[]>([]);

  const { portfolio } = usePortfolio(selectedId);

  const riskPositions = Array.isArray(portfolio?.holdings)
    ? portfolio.holdings.map((h: any) => ({
        symbol: h.ticker,
        marketValue: safeNumber(h.marketValue),
      }))
    : [];

  const {
    metrics,
    isLoading: riskLoading,
    error: riskError,
    refresh,
  } = useRiskMetrics(selectedId, riskPositions, { method, confidenceLevel: confidence, timeHorizon: horizon });

  const advanced = useAdvancedRisk({
    portfolioId: selectedId,
    holdings: Array.isArray(portfolio?.holdings) ? (portfolio.holdings as any[]) : [],
    baseCurrency: portfolio?.currency || "USD",
    benchmark: (portfolio as any)?.benchmark || "SPY",
  });

  useEffect(() => {
    riskApi.getMethods().then((data) => {
      setMethods(data.methods || []);
    }).catch(() => {});
  }, []);

  const selectedPortfolio = portfolios.find((p) => p.id === selectedId);
  const totalValue = portfolio?.totalValue || 0;

  const handleRunAnalysis = () => {
    refresh();
  };

  const varData = metrics?.var;
  const cvarData = metrics?.cvar;

  return {
    portfolios,
    portfoliosLoading,
    selectedId,
    setSelectedId,
    method,
    setMethod: onMethodChange,
    confidence,
    setConfidence,
    horizon,
    setHorizon,
    methods,
    selectedPortfolio,
    totalValue,
    metrics,
    riskLoading,
    riskError,
    handleRunAnalysis,
    varData,
    cvarData,
    advanced,
    portfolio,
  };
}