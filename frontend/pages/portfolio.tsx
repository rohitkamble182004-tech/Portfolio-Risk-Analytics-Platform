// frontend/pages/portfolio.tsx — Single Shared Layout

import React from "react";
import type { NextPage } from "next";
import Head from "next/head";
import Link from "next/link";
import { safeString, safeDate } from "../utils/dataAdapter";
import { usePortfolioPage } from "../hooks/usePortfolioPage";
import { AppShell } from "../components/Layout/AppShell";
import { PortfolioStatGrid } from "../components/portfolio/Summary/PortfolioStatGrid";
import { PortfolioTabBar } from "../components/portfolio/Tabs/PortfolioTabBar";
import { HoldingsTabContent } from "../components/portfolio/Tabs/HoldingsTabContent";
import { RiskTabContent } from "../components/portfolio/Tabs/RiskTabContent";
import { AllocationTabContent } from "../components/portfolio/Tabs/AllocationTabContent";
import { PerformanceTabContent } from "../components/portfolio/Tabs/PerformanceTabContent";
import { NewPortfolioPanel } from "../components/portfolio/Dialogs/NewPortfolioPanel";
import { AddHoldingPanel } from "../components/portfolio/Dialogs/AddHoldingPanel";
import { portfolioPageStyles } from "../styles/pages/portfolioPage.styles";
import { BottomTabBar } from "../constants/navigation";

const PortfolioPage: NextPage = () => {
  const {
    router,
    portfolioId,
    showNewForm,
    setShowNewForm,
    showAddHolding,
    setShowAddHolding,
    portfolio,
    isLoading,
    metrics,
    riskLoading,
    isSubmitting,
    mutationError,
    tab,
    setTab,
    fmt,
    handleCreatePortfolio,
    handleAddHolding,
    handleRemoveHolding,
    handleRefreshPrices,
  } = usePortfolioPage();

  const headerLabel = showNewForm
    ? "New Portfolio"
    : !isLoading && portfolio
      ? safeString(portfolio.name)
      : null;

  return (
    <>
    
      <Head>
        <title>
          {showNewForm
            ? "New Portfolio — RiskLens"
            : isLoading
              ? "Portfolio — RiskLens"
              : !portfolio
                ? "Not Found — RiskLens"
                : `${safeString(portfolio.name)} — RiskLens`
          }
        </title>
      </Head>

      <AppShell active="portfolio" headerCenter={headerLabel}>
        {showNewForm ? (
          <NewPortfolioPanel
            onSubmit={handleCreatePortfolio}
            onCancel={() => {
              setShowNewForm(false);
              if (portfolioId) {
                router.push(`/portfolio?id=${portfolioId}`);
              } else {
                router.push("/portfolio");
              }
            }}
            isSubmitting={isSubmitting}
            mutationError={mutationError}
          />
        ) : isLoading ? (
          <div className="loading-state">
            <span className="spinner" style={{ width: 32, height: 32 }} />
          </div>
        ) : !portfolio ? (
          <div className="empty-state">
            <h3>Portfolio not found</h3>
            <Link href="/" className="btn btn-primary" style={{ marginTop: 12 }}>
              Go to Dashboard
            </Link>
          </div>
        ) : (
          <>
            <div className="page-header">
              <div>
                <div className="page-header__breadcrumb">
                  <Link href="/" className="page-header__breadcrumb-link">← Dashboard</Link>
                  <button className="btn btn-ghost btn-xs" onClick={() => setShowNewForm(true)}>
                    ✎ Edit
                  </button>
                </div>
                <h1 className="page-header__title">{safeString(portfolio.name)}</h1>
                <p className="page-header__sub">
                  {Array.isArray(portfolio.holdings) ? portfolio.holdings.length : 0} holdings · {portfolio.currency || "USD"} ·{" "}
                  Updated {safeDate(portfolio.updatedAt)}
                </p>
              </div>
              <div className="page-header__actions">
                <button className="btn btn-secondary btn-sm" onClick={handleRefreshPrices} disabled={isSubmitting}>
                  {isSubmitting ? <span className="spinner" /> : "↻"} Refresh Prices
                </button>
                <Link href={`/simulation?portfolioId=${portfolio.id}`} className="btn btn-secondary btn-sm">
                  Simulate
                </Link>
                <button className="btn btn-primary btn-sm" onClick={() => setShowAddHolding(true)}>
                  + Add Holding
                </button>
              </div>
            </div>

            <PortfolioStatGrid portfolio={portfolio} metrics={metrics} fmt={fmt} />

            {showAddHolding && (
              <AddHoldingPanel
                onSubmit={handleAddHolding}
                onCancel={() => setShowAddHolding(false)}
                isSubmitting={isSubmitting}
                mutationError={mutationError}
              />
            )}

            <PortfolioTabBar active={tab} onChange={setTab} />

            {tab === "holdings" && (
              <HoldingsTabContent portfolio={portfolio} metrics={metrics} onRemoveHolding={handleRemoveHolding} />
            )}

            {tab === "risk" && (
              <RiskTabContent
                riskLoading={riskLoading}
                metrics={metrics}
                fmt={fmt}
                onAddHolding={() => setShowAddHolding(true)}
              />
            )}

            {tab === "allocation" && <AllocationTabContent portfolio={portfolio} />}

            {tab === "performance" && <PerformanceTabContent />}
          </>
        )}
      </AppShell>

      <BottomTabBar active="portfolio" />

      <style>{portfolioPageStyles}</style>
    </>
  );
};

export default PortfolioPage;