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
import { TransactionsTabContent } from "../components/portfolio/Tabs/TransactionsTabContent";
import { AiInsightsPanel } from "../components/portfolio/AiInsightsPanel";
import { NewPortfolioPanel } from "../components/portfolio/Dialogs/NewPortfolioPanel";
import { AddHoldingPanel } from "../components/portfolio/Dialogs/AddHoldingPanel";
import PortfolioLiveValueCard from "../components/portfolio/PortfolioLiveValueCard";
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
    refresh,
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
      ? (safeString(portfolio.name) === "—" ? "Untitled Portfolio" : safeString(portfolio.name))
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
                <h1 className="page-header__title">{safeString(portfolio.name) === "—" ? "Untitled Portfolio" : safeString(portfolio.name)}</h1>
                <p className="page-header__sub">
                  {Array.isArray(portfolio.holdings) ? portfolio.holdings.length : 0} holdings · {portfolio.currency || "USD"} ·{" "}
                  Updated {safeDate(portfolio.updatedAt)}
                </p>
              </div>
              <div className="page-header__actions">
                <button className="btn btn-secondary btn-sm" onClick={async () => {
                  const name = prompt('Rename portfolio', safeString(portfolio.name));
                  if (!name || !name.trim()) return;
                  try { await (await import('../services/portfolioApi')).portfolioApi.patch(portfolio.id, { name: name.trim() }); refresh(); } catch (e:any) { alert(e?.message || 'Rename failed'); }
                }}>Rename</button>
                <button className="btn btn-secondary btn-sm" onClick={async () => {
                  if (!confirm('Archive/delete this portfolio? This removes it from the active list.')) return;
                  try { await (await import('../services/portfolioApi')).portfolioApi.delete(portfolio.id); router.push('/'); } catch (e:any) { alert(e?.message || 'Archive failed'); }
                }}>Archive</button>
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

            <PortfolioLiveValueCard portfolioId={String(portfolio.id)} />

            <PortfolioStatGrid portfolio={portfolio} metrics={metrics} fmt={fmt} />

            <AiInsightsPanel portfolioId={portfolio.id} />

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

            {tab === "performance" && <PerformanceTabContent portfolioId={portfolio.id} />}

            {tab === "transactions" && <TransactionsTabContent portfolioId={portfolio.id} />}

            <div style={{marginTop:24, background:'var(--bg-surface,#fff)', border:'1px solid var(--border,#d0d7de)', borderRadius:12, padding:20}}>
              <h3 style={{marginTop:0}}>Transactions</h3>
              {Array.isArray((portfolio as any).transactions) && (portfolio as any).transactions.length > 0 ? (
                <div className="table-wrap">
                  <table className="data-table">
                    <thead><tr><th>Date</th><th>Type</th><th>Symbol</th><th className="col-right">Qty</th><th className="col-right">Price</th><th>Currency</th></tr></thead>
                    <tbody>
                      {(portfolio as any).transactions.map((t:any) => (
                        <tr key={t.id || `${t.symbol}-${t.date}`}>
                          <td>{safeDate(t.date || t.createdAt)}</td>
                          <td>{t.type || t.side || '—'}</td>
                          <td>{t.symbol || t.ticker || '—'}</td>
                          <td className="col-right col-mono">{t.quantity ?? '—'}</td>
                          <td className="col-right col-mono">{t.price ?? '—'}</td>
                          <td>{t.currency || portfolio.currency || 'USD'}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              ) : (
                <div className="empty-state" style={{padding:'16px 0'}}>
                  <p style={{margin:0, color:'var(--text-secondary,#57606a)'}}>No transactions recorded for this portfolio yet. Add holdings or record trades to see history here.</p>
                </div>
              )}
            </div>
          </>
        )}
      </AppShell>

      <BottomTabBar active="portfolio" />

      <style>{portfolioPageStyles}</style>
    </>
  );
};

export default PortfolioPage;