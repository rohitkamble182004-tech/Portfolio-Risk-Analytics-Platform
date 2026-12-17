// frontend/pages/risk/var.tsx — Fixed Mobile, Tablet & Desktop

import React from "react";
import type { NextPage } from "next";
import Head from "next/head";
import { useRiskMetricsPage } from "../../hooks/useRiskMetricsPage";
import { AppShell } from "../../components/Layout/AppShell";
import { PortfolioSelectorBar } from "../../components/risk/var/PortfolioSelectorBar";
import { VarControlsPanel } from "../../components/risk/var/VarControlsPanel";
import { VarResultsPanel } from "../../components/risk/var/VarResultsPanel";
import { AdvancedRiskPanel } from "../../components/risk/var/AdvancedRiskPanel";
import { StressScenarioCard } from "../../components/risk/var/StressScenarioCard";
import { varPageStyles } from "../../styles/pages/varPage.styles";
import { BottomTabBar } from "../../constants/navigation";

const VaRPage: NextPage = () => {
  const {
    portfolios,
    portfoliosLoading,
    selectedId,
    setSelectedId,
    method,
    setMethod,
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
  } = useRiskMetricsPage();

  return (
    <>
      <Head><title>VaR / CVaR — RiskLens</title></Head>
      <AppShell active="var" headerCenter={selectedPortfolio?.name}>
        <div className="page-header">
          <div>
            <h1 className="page-header__title">Value at Risk (VaR) & CVaR</h1>
            <p className="page-header__sub">
              Measure portfolio risk using Value at Risk and Conditional Value at Risk
            </p>
          </div>
        </div>

        <PortfolioSelectorBar
          portfolios={portfolios}
          portfoliosLoading={portfoliosLoading}
          selectedId={selectedId}
          onSelect={setSelectedId}
          selectedPortfolio={selectedPortfolio}
          totalValue={totalValue}
        />

        {!selectedId ? (
          <div className="empty-state" style={{ marginTop: 24 }}>
            <div className="empty-state__icon">📊</div>
            <h3>Select a portfolio to analyze</h3>
            <p>Choose a portfolio above to view its VaR and CVaR metrics.</p>
          </div>
        ) : (
          <div className="var-layout">
            <VarControlsPanel
              confidence={confidence}
              onConfidenceChange={setConfidence}
              horizon={horizon}
              onHorizonChange={setHorizon}
              methods={methods}
              method={method}
              onMethodChange={setMethod}
              riskLoading={riskLoading}
              onRunAnalysis={handleRunAnalysis}
            />
            <VarResultsPanel
              riskLoading={riskLoading}
              riskError={riskError}
              varData={varData}
              cvarData={cvarData}
              metrics={metrics}
              confidence={confidence}
            />
          </div>
        )}

        {selectedId && (
          <>
            <AdvancedRiskPanel
              data={advanced.data}
              isLoading={advanced.isLoading}
              error={advanced.error}
              onRun={advanced.run}
            />
            <StressScenarioCard
              holdings={Array.isArray(portfolio?.holdings) ? (portfolio.holdings as any[]) : []}
              totalValue={totalValue}
              portfolioId={selectedId}
            />
          </>
        )}
      </AppShell>

      <BottomTabBar active="risk" />

      <style>{varPageStyles}</style>
    </>
  );
};

export default VaRPage;