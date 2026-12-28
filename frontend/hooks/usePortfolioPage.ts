import { useState, useEffect } from "react";
import { useRouter } from "next/router";
import { usePortfolio, usePortfolioMutations } from "./usePortfolio";
import { useRiskMetrics } from "./useRiskMetrics";
import { safeNumber } from "../utils/dataAdapter";

export type PortfolioPageTab = "holdings" | "risk" | "allocation" | "performance" | "transactions";

export function usePortfolioPage() {
  const router = useRouter();
  const portfolioId = (router.query.id as string) ?? null;

  const showNewFormFromQuery = router.query.new === "true";
  const [showNewForm, setShowNewForm] = useState(!portfolioId || showNewFormFromQuery);
  const [showAddHolding, setShowAddHolding] = useState(false);

  useEffect(() => {
    if (router.query.new === "true") {
      setShowNewForm(true);
    }
  }, [router.query.new]);

  const { portfolio, isLoading, refresh } = usePortfolio(portfolioId);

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
  } = useRiskMetrics(portfolioId, riskPositions);

  const { addHolding, removeHolding, refreshPrices, createPortfolio, isSubmitting, mutationError } =
    usePortfolioMutations();

  const [tab, setTab] = useState<PortfolioPageTab>("holdings");

  const handleCreatePortfolio = async (payload: any) => {
    const p = await createPortfolio(payload);
    if (p) {
      router.push(`/portfolio?id=${p.id}`);
      setShowNewForm(false);
    }
  };

  const handleAddHolding = async (payload: any) => {
    if (!portfolioId) return;
    const p = await addHolding(portfolioId, payload);
    if (p) {
      setShowAddHolding(false);
      refresh();
    }
  };

  const handleRemoveHolding = async (holdingId: string) => {
    if (!portfolioId || !confirm("Remove this holding?")) return;
    await removeHolding(portfolioId, holdingId);
    refresh();
  };

  const handleRefreshPrices = async () => {
    if (!portfolioId) return;
    await refreshPrices(portfolioId);
    refresh();
  };

  const fmt = (n: number) =>
    new Intl.NumberFormat("en-US", { style: "currency", currency: "USD" }).format(safeNumber(n));

  return {
    router,
    portfolioId,
    showNewForm,
    setShowNewForm,
    showAddHolding,
    setShowAddHolding,
    portfolio,
    isLoading,
    refresh,
    metrics,
    riskLoading,
    riskError,
    isSubmitting,
    mutationError,
    tab,
    setTab,
    fmt,
    handleCreatePortfolio,
    handleAddHolding,
    handleRemoveHolding,
    handleRefreshPrices,
  };
}