import { useState, useEffect } from "react";
import { useRouter } from "next/router";
import { usePortfolio, usePortfolioList } from "./usePortfolio";
import { useSimulation } from "./useSimulation";
import { simulationApi } from "../services/simulationApi";

export function useSimulationPage() {
  const router = useRouter();
  const initialId = (router.query.portfolioId as string) ?? null;

  const { portfolios, isLoading: portfoliosLoading } = usePortfolioList();
  const [selectedId, setSelectedId] = useState<string | null>(initialId);

  const [numSims, setNumSims] = useState<number>(5000);
  const [horizonDays, setHorizonDays] = useState<number>(252);
  const [confidence, setConfidence] = useState<number>(0.95);
  const [loadingDefaults, setLoadingDefaults] = useState<boolean>(true);

  const { results, isRunning, error, runSimulation, reset } = useSimulation(selectedId);
  const { portfolio } = usePortfolio(selectedId);

  useEffect(() => {
    simulationApi.getDefaults()
      .then((d) => {
        setNumSims(d.num_simulations || 5000);
        setHorizonDays(d.time_horizon || 252);
        setConfidence(d.confidence_level || 0.95);
        setLoadingDefaults(false);
      })
      .catch(() => {
        setLoadingDefaults(false);
      });
  }, []);

  const selectedPortfolio = portfolios.find((p) => p.id === selectedId);

  const totalMarketValue =
    portfolio?.holdings?.reduce(
      (s, h) => s + (h.marketValue || 0),
      0
    ) ?? 0;

  const positions =
    portfolio?.holdings
      ?.map((h) => ({
        symbol: h.ticker,
        weight:
          totalMarketValue > 0
            ? (h.marketValue || 0) / totalMarketValue
            : 0,
        marketValue: h.marketValue || 0,
      }))
      .filter(
        (p) =>
          Number.isFinite(p.weight) &&
          p.weight > 0 &&
          Number.isFinite(p.marketValue) &&
          p.marketValue > 0
      ) ?? [];

  const fmtC = (n: number) => {
    if (n == null || !Number.isFinite(n)) return "—";
    return new Intl.NumberFormat("en-US", { style: "currency", currency: "USD", notation: "compact", maximumFractionDigits: 2 }).format(n);
  };

  const handleSelectPortfolio = (id: string | null) => {
    setSelectedId(id);
    reset();
  };

  const handleRun = () => {
    if (!selectedId || !positions.length) {
      alert("Add holdings first.");
      return;
    }

    const cleanPositions = positions.filter(
      (p) =>
        Number.isFinite(p.weight) &&
        p.weight > 0,
    );

    const portfolioValue = totalMarketValue > 0 ? totalMarketValue : 100000;

    runSimulation(
      {
        numSimulations: numSims,
        horizonDays,
        confidenceLevel: confidence,
      },
      cleanPositions,
      portfolioValue,
    );
  };

  return {
    portfolios,
    portfoliosLoading,
    selectedId,
    handleSelectPortfolio,
    numSims,
    setNumSims,
    horizonDays,
    setHorizonDays,
    confidence,
    setConfidence,
    loadingDefaults,
    results,
    isRunning,
    error,
    reset,
    selectedPortfolio,
    totalMarketValue,
    fmtC,
    handleRun,
  };
}