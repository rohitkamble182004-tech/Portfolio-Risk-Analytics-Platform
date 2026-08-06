// frontend/pages/index.tsx (Dashboard) - Upgraded Desktop UI

import React from "react";
import type { NextPage } from "next";
import Head from "next/head";
import Link from "next/link";
import { useDashboardPage } from "../hooks/useDashboardPage";
import { AppShell } from "../components/Layout/AppShell";
import { MarketTickerBar } from "../components/dashboard/MarketTickerBar";
import { DashboardStatGrid } from "../components/dashboard/DashboardStatGrid";
import { PortfolioListSection } from "../components/dashboard/PortfolioListSection";
import { dashboardPageStyles } from "../styles/pages/dashboardPage.styles";
import { BottomTabBar } from "../constants/navigation";

const Dashboard: NextPage = () => {
  const {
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
  } = useDashboardPage();

  return (
    <>
      <Head>
        <title>Dashboard — RiskLens</title>
        <meta name="viewport" content="width=device-width, initial-scale=1" />
      </Head>

      <AppShell active="dashboard" headerCenter="Dashboard">
        <div className="page-header">
          <div>
            <h1 className="page-header__title">Dashboard</h1>
            <p className="page-header__sub">
              Overview of all portfolios and risk exposure
            </p>
          </div>
          <div className="page-header__actions">
            <button className="btn btn-secondary btn-sm" onClick={refresh}>
              ↻ Refresh
            </button>
            <Link href="/portfolio?new=true" className="btn btn-primary">
              <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.5">
                <line x1="12" y1="5" x2="12" y2="19" /><line x1="5" y1="12" x2="19" y2="12" />
              </svg>
              New Portfolio
            </Link>
          </div>
        </div>

        <MarketTickerBar />

        {error && (
          <div className="alert alert-error animate-in" style={{ marginBottom: 16 }}>
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
              <circle cx="12" cy="12" r="10" />
              <line x1="12" y1="8" x2="12" y2="12" />
              <line x1="12" y1="16" x2="12.01" y2="16" />
            </svg>
            {error}
          </div>
        )}

        <DashboardStatGrid
          portfolios={portfolios}
          totalValue={totalValue}
          avgReturn={avgReturn}
          totalPositions={totalPositions}
          isLoadingRisk={isLoadingRisk}
          aggregatedVaR={aggregatedVaR}
          aggregatedSharpe={aggregatedSharpe}
          lastUpdated={lastUpdated}
          fmtCurrency={fmtCurrency}
        />

        <PortfolioListSection
          portfolios={portfolios}
          isLoading={isLoading}
          onDelete={handleDelete}
          isSubmitting={isSubmitting}
        />
      </AppShell>

      <BottomTabBar active="dashboard" />

      <style dangerouslySetInnerHTML={{ __html: dashboardPageStyles }} />
    </>
  );
};

export default Dashboard;