// frontend/pages/simulation.tsx - Updated with consistent sidebar and bottom tab nav

import React from "react";
import type { NextPage } from "next";
import Head from "next/head";
import { useSimulationPage } from "../hooks/useSimulationPage";
import { AppShell } from "../components/Layout/AppShell";
import { SimPortfolioSelectorBar } from "../components/simulation/SimPortfolioSelectorBar";
import { SimControlsPanel } from "../components/simulation/SimControlsPanel";
import { SimResultsPanel } from "../components/simulation/SimResultsPanel";
import { simulationPageStyles } from "../styles/pages/simulationPage.styles";
import { BottomTabBar } from "../constants/navigation";

const SimulationPage: NextPage = () => {
  const {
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
  } = useSimulationPage();

  // if (loadingDefaults) {
  //   return (
  //     <>
  //       <Head><title>Simulation — RiskLens</title></Head>
  //       <AppShell active="simulation">
  //         <div style={{ display: "flex", alignItems: "center", justifyContent: "center", minHeight: "60vh" }}>
  //           <span className="spinner" style={{ width: 32, height: 32 }} />
  //         </div>
  //       </AppShell>
  //     </>
  //   );
  // }

  return (
    <>
      <Head><title>Simulation — RiskLens</title></Head>
      <AppShell active="simulation" headerCenter={selectedPortfolio?.name}>
        <div className="page-header">
          <div>
            <h1 className="page-header__title">Monte Carlo Simulation</h1>
            <p className="page-header__sub">
              Model thousands of future portfolio trajectories using GBM
            </p>
          </div>
        </div>

        <SimPortfolioSelectorBar
          portfolios={portfolios}
          portfoliosLoading={portfoliosLoading}
          selectedId={selectedId}
          onSelect={handleSelectPortfolio}
          selectedPortfolio={selectedPortfolio}
          totalMarketValue={totalMarketValue}
          fmtC={fmtC}
        />

        {!selectedId ? (
          <div className="empty-state" style={{ marginTop: 24 }}>
            <div className="empty-state__icon">📊</div>
            <h3>Select a portfolio to begin</h3>
            <p>Choose a portfolio above, configure parameters, and run the simulation.</p>
          </div>
        ) : (
          <div className="sim-layout">
            <SimControlsPanel
              numSims={numSims}
              onNumSimsChange={setNumSims}
              horizonDays={horizonDays}
              onHorizonDaysChange={setHorizonDays}
              confidence={confidence}
              onConfidenceChange={setConfidence}
              isRunning={isRunning}
              results={results}
              onRun={handleRun}
              onReset={reset}
            />

            <SimResultsPanel
              error={error}
              isRunning={isRunning}
              numSims={numSims}
              results={results}
              confidence={confidence}
              fmtC={fmtC}
            />
          </div>
        )}
      </AppShell>

      <BottomTabBar active="simulation" />

      <style dangerouslySetInnerHTML={{ __html: simulationPageStyles }} />
    </>
  );
};

export default SimulationPage;