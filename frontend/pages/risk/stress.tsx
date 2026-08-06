// frontend/pages/risk/stress.tsx — Fixed Mobile, Tablet & Desktop

import React from "react";
import type { NextPage } from "next";
import Head from "next/head";
import { useStressPage } from "../../hooks/useStressPage";
import { AppShell } from "../../components/Layout/AppShell";
import { StressPortfolioSelectorBar } from "../../components/risk/stress/StressPortfolioSelectorBar";
import { StressScenarioPanel } from "../../components/risk/stress/StressScenarioPanel";
import { StressResultsColumn } from "../../components/risk/stress/StressResultsColumn";
import { stressPageStyles } from "../../styles/pages/stressPage.styles";
import { BottomTabBar } from "../../constants/navigation";

const StressPage: NextPage = () => {
  const {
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
  } = useStressPage();

  return (
    <>
      <Head><title>Stress Tests — RiskLens</title></Head>
      <AppShell active="stress" headerCenter={selectedPortfolio?.name}>
        <div className="page-header">
          <div>
            <h1 className="page-header__title">Stress Tests</h1>
            <p className="page-header__sub">
              Simulate extreme market scenarios to assess portfolio vulnerability
            </p>
          </div>
        </div>

        <StressPortfolioSelectorBar
          portfolios={portfolios}
          portfoliosLoading={portfoliosLoading}
          selectedId={selectedId}
          onSelect={handleSelectPortfolio}
          selectedPortfolio={selectedPortfolio}
        />

        {!selectedId ? (
          <div className="empty-state" style={{ marginTop: 24 }}>
            <div className="empty-state__icon">📊</div>
            <h3>Select a portfolio to test</h3>
            <p>Choose a portfolio above to run stress tests.</p>
          </div>
        ) : (
          <div className="stress-layout">
            <StressScenarioPanel
              scenarios={scenarios}
              activeScenario={activeScenario}
              onSelectScenario={handleSelectScenario}
              onRunScenario={handleRunScenario}
            />
            <StressResultsColumn
              result={result}
              portfolio={portfolio}
              scenario={selectedScenario}
            />
          </div>
        )}
      </AppShell>

      <BottomTabBar active="risk" />

      <style>{stressPageStyles}</style>
    </>
  );
};

export default StressPage;