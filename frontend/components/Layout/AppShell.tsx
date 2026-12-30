import React from "react";
import Link from "next/link";
import { ICONS } from "../../constants/navigation";
import { usePortfolioList } from "../../hooks/usePortfolio";

// Sidebar has 6 distinct destinations (VaR and Stress are separate links),
// one more than the 5-item mobile NavKey, so it gets its own key type.
export type SidebarActiveKey =
  | "dashboard"
  | "markets"
  | "portfolio"
  | "simulation"
  | "var"
  | "stress"
  | "settings";

const MARKET_ICON = (
  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8">
    <polyline points="3 17 9 11 13 15 21 7" />
    <line x1="3" y1="21" x2="21" y2="21" />
  </svg>
);

const STRESS_ICON = (
  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8">
    <line x1="18" y1="20" x2="18" y2="10" />
    <line x1="12" y1="20" x2="12" y2="4" />
    <line x1="6" y1="20" x2="6" y2="14" />
  </svg>
);

export function AppShell({
  active,
  headerCenter,
  children,
}: {
  active: SidebarActiveKey;
  headerCenter?: React.ReactNode;
  children: React.ReactNode;
}) {
  const { portfolios } = usePortfolioList();
  const portfolioCount = Array.isArray(portfolios) ? portfolios.length : 0;

  const itemClass = (key: SidebarActiveKey) => `sidebar-item ${active === key ? "active" : ""}`;

  return (
    <div className="app-shell">
      {/* ─── Header ─────────────────────────────────────────────── */}
      <header className="app-header">
        <Link href="/" className="app-header__brand">
          <div className="app-header__brand-icon">
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="#02030a" strokeWidth="2.5">
              <polyline points="22 12 18 12 15 21 9 3 6 12 2 12" />
            </svg>
          </div>
          <span className="app-header__brand-text">RiskLens</span>
        </Link>
        <div className="app-header__center">
          {headerCenter && <div className="app-header__portfolio-name">{headerCenter}</div>}
        </div>
        <div className="app-header__right">
          <div className="app-header__status">
            <div className="status-dot" />
            <span className="app-header__status-text">Live</span>
          </div>
        </div>
      </header>

      {/* ─── Sidebar ────────────────────────────────────────────── */}
      <aside className="app-sidebar">
        <div className="sidebar-section">Main</div>
        <Link href="/" className={itemClass("dashboard")}>
          <span className="sidebar-item__icon">{ICONS.dashboard}</span>
          Dashboard
        </Link>
        <Link href="/markets" className={itemClass("markets")}>
          <span className="sidebar-item__icon">{MARKET_ICON}</span>
          Markets
        </Link>
        <Link href="/portfolio" className={itemClass("portfolio")}>
          <span className="sidebar-item__icon">{ICONS.portfolio}</span>
          Portfolios
          {portfolioCount > 0 && <span className="sidebar-badge">{portfolioCount}</span>}
        </Link>
        <Link href="/simulation" className={itemClass("simulation")}>
          <span className="sidebar-item__icon">{ICONS.simulation}</span>
          Simulation
        </Link>

        <div className="sidebar-section" style={{ marginTop: 8 }}>Risk</div>
        <Link href="/risk/var" className={itemClass("var")}>
          <span className="sidebar-item__icon">{ICONS.risk}</span>
          VaR / CVaR
        </Link>
        <Link href="/risk/stress" className={itemClass("stress")}>
          <span className="sidebar-item__icon">{STRESS_ICON}</span>
          Stress Tests
        </Link>

        <div className="sidebar-section" style={{ marginTop: 8 }}>Settings</div>
        <Link href="/settings" className={itemClass("settings")}>
          <span className="sidebar-item__icon">{ICONS.settings}</span>
          Preferences
        </Link>
      </aside>

      {/* ─── Main Content ──────────────────────────────────────── */}
      <main className="page-content animate-in">{children}</main>
    </div>
  );
}