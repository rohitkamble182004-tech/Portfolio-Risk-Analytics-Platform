import { useState } from "react";
import { usePortfolioList, usePortfolio } from "./usePortfolio";
import { safeNumber } from "../utils/dataAdapter";

export const STRESS_SCENARIOS = [
  {
    id: "market_crash",
    name: "Market Crash",
    icon: "📉",
    description: "Global equity market decline of 20-30%",
    impact: 25,
    parameters: { decline: 0.25, volatility: 2.5 },
  },
  {
    id: "rate_hike",
    name: "Rate Hike",
    icon: "📈",
    description: "Interest rates increase by 200-300 bps",
    impact: 15,
    parameters: { rateHike: 0.025, duration: 8 },
  },
  {
    id: "sector_shock",
    name: "Sector Shock",
    icon: "🏭",
    description: "Sector-specific disruption (e.g., tech, energy)",
    impact: 18,
    parameters: { sector: "technology", decline: 0.18 },
  },
  {
    id: "vol_spike",
    name: "Volatility Spike",
    icon: "⚡",
    description: "VIX spikes to 40+ with market dislocation",
    impact: 20,
    parameters: { vix: 45, correlation: 0.6 },
  },
  {
    id: "liquidity_crisis",
    name: "Liquidity Crisis",
    icon: "💧",
    description: "Sudden drying up of market liquidity",
    impact: 30,
    parameters: { spreadMultiplier: 3.0, depth: 0.4 },
  },
];

export function useStressPage() {
  const { portfolios, isLoading: portfoliosLoading } = usePortfolioList();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [activeScenario, setActiveScenario] = useState<string | null>("market_crash");
  const [result, setResult] = useState<any>(null);

  const { portfolio } = usePortfolio(selectedId);

  const scenarios = STRESS_SCENARIOS;

  const handleSelectPortfolio = (id: string | null) => {
    setSelectedId(id);
    setResult(null);
  };

  const handleSelectScenario = (id: string) => {
    setActiveScenario(id);
    setResult(null);
  };

  const handleRunScenario = () => {
    const selected = scenarios.find(s => s.id === activeScenario);
    if (!selected || !portfolio) return;

    const totalValue = safeNumber(portfolio.totalValue || 0);
    const lossPct = -(selected.impact / 100);
    const lossAmount = totalValue * lossPct;

    const holdings = portfolio.holdings?.map((h: any) => ({
      ticker: h.ticker,
      impactPct: -(selected.impact / 100) * (0.7 + Math.random() * 0.6),
      name: h.name || h.ticker,
    })) || [];

    setResult({
      scenarioId: selected.id,
      lossAmount,
      lossPct,
      holdings: holdings.slice(0, 8),
    });
  };

  const selectedScenario = scenarios.find(s => s.id === activeScenario);
  const selectedPortfolio = portfolios.find((p) => p.id === selectedId);

  return {
    portfolios,
    portfoliosLoading,
    selectedId,
    handleSelectPortfolio,
    activeScenario,
    handleSelectScenario,
    result,
    portfolio,
    scenarios,
    handleRunScenario,
    selectedScenario,
    selectedPortfolio,
  };
}