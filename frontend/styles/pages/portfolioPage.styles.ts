// Extracted verbatim from the inline <style> block that used to live in pages/portfolio.tsx.
// Only portfolio-specific styles remain. All shared styles moved to globals.css.

export const portfolioPageStyles = `
  /* ─── Create Portfolio specific styles ─────────────────────────────────── */
  .new-portfolio-container {
    width: 100%;
    max-width: 560px;
    margin: 0 auto;
    padding-bottom: 20px;
  }

  .page-header--new-portfolio {
    margin-bottom: 20px;
  }
  .page-header--new-portfolio .page-header__title {
    font-size: 1.4rem;
    font-weight: 600;
    font-family: var(--font-display);
    color: var(--text-primary);
    margin: 0 0 4px 0;
  }
  .page-header--new-portfolio .page-header__sub {
    font-size: 0.85rem;
    color: var(--text-muted);
    margin: 0;
  }

  .card--new-portfolio {
    background: var(--bg-surface);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-xl);
    padding: 24px;
  }

  /* ─── Page header breadcrumb ───────────────────────────────────────────── */
  .page-header__breadcrumb {
    display: flex;
    align-items: center;
    gap: 8px;
    margin-bottom: 4px;
    flex-wrap: wrap;
  }
  .page-header__breadcrumb-link {
    color: var(--text-muted);
    font-size: 0.78rem;
    text-decoration: none;
  }
  .page-header__breadcrumb-link:hover {
    color: var(--text-secondary);
  }

  /* ─── Holdings table specific ──────────────────────────────────────────── */
  .holding-ticker {
    font-family: var(--font-mono);
    font-weight: 700;
    color: var(--cyan);
    font-size: 0.85rem;
  }
  .holding-name {
    color: var(--text-secondary);
    font-size: 0.82rem;
  }

  .holdings-tab {
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .risk-tab {
    display: flex;
    flex-direction: column;
    gap: 14px;
  }

  /* ─── Allocation donut ──────────────────────────────────────────────────── */
  .allocation-donut {
    display: flex;
    gap: 24px;
    align-items: center;
    flex-wrap: wrap;
  }
  .allocation-donut__chart {
    width: 180px;
    height: 180px;
    flex-shrink: 0;
  }
  .allocation-donut__legend {
    flex: 1;
    display: flex;
    flex-direction: column;
    gap: 6px;
    min-width: 140px;
  }
  .allocation-donut__legend-item {
    display: flex;
    align-items: center;
    gap: 8px;
    cursor: pointer;
    transition: opacity 0.15s;
    padding: 2px 0;
  }
  .allocation-donut__legend-color {
    width: 8px;
    height: 8px;
    border-radius: 2px;
    flex-shrink: 0;
  }
  .allocation-donut__legend-name {
    font-family: var(--font-mono);
    font-size: 0.78rem;
    color: var(--text-secondary);
    flex: 1;
  }
  .allocation-donut__legend-pct {
    font-family: var(--font-mono);
    font-size: 0.78rem;
    color: var(--text-primary);
    font-weight: 500;
  }

  /* ─── Asset class row ──────────────────────────────────────────────────── */
  .asset-class-row {
    display: flex;
    justify-content: space-between;
    margin-bottom: 4px;
    font-size: 0.82rem;
  }
  .asset-class-row__label {
    color: var(--text-secondary);
  }
  .asset-class-row__value {
    font-family: var(--font-mono);
    color: var(--text-primary);
  }
  .asset-class-row__track {
    height: 5px;
    background: var(--bg-elevated);
    border-radius: 99px;
    overflow: hidden;
  }
  .asset-class-row__fill {
    height: 100%;
    border-radius: 99px;
  }

  /* ─── Risk allocation gauge ────────────────────────────────────────────── */
  .risk-allocation-gauge {
    display: flex;
    gap: 20px;
    align-items: center;
    flex-wrap: wrap;
  }
  .risk-allocation-gauge__bars {
    flex: 1;
    min-width: 160px;
    display: flex;
    flex-direction: column;
    gap: 10px;
  }
  .risk-allocation-gauge__bar-label {
    display: flex;
    justify-content: space-between;
    font-size: 0.78rem;
    margin-bottom: 4px;
  }
  .risk-allocation-gauge__bar-label span:first-child {
    color: var(--text-secondary);
  }
  .risk-allocation-gauge__bar-label span:last-child {
    font-family: var(--font-mono);
    color: var(--text-primary);
  }
  .risk-allocation-gauge__bar-track {
    height: 6px;
    background: var(--bg-elevated);
    border-radius: 99px;
    overflow: hidden;
  }
  .risk-allocation-gauge__bar-fill {
    height: 100%;
    border-radius: 99px;
  }
  .risk-allocation-gauge__beta {
    width: 88px;
    height: 88px;
    flex-shrink: 0;
    border-radius: 50%;
    border: 3px solid var(--cyan);
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
  }
  .risk-allocation-gauge__beta-value {
    font-family: var(--font-mono);
    font-size: 1.3rem;
    font-weight: 700;
    color: var(--text-primary);
  }
  .risk-allocation-gauge__beta-label {
    font-size: 0.6rem;
    color: var(--text-muted);
  }

  /* ─── Metric row ────────────────────────────────────────────────────────── */
  .metric-row {
    display: flex;
    justify-content: space-between;
    align-items: center;
    padding: 8px 0;
    border-bottom: 1px solid var(--border-subtle);
  }
  .metric-row:last-child {
    border-bottom: none;
  }
  .metric-row__label {
    font-size: 0.82rem;
    color: var(--text-secondary);
  }
  .metric-row__tooltip {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    margin-left: 4px;
    width: 14px;
    height: 14px;
    border-radius: 50%;
    background: var(--bg-elevated);
    border: 1px solid var(--border-base);
    font-size: 0.6rem;
    color: var(--text-muted);
    cursor: help;
  }
  .metric-row__value {
    font-family: var(--font-mono);
    font-size: 0.85rem;
    font-weight: 500;
  }

  /* ─── Portfolio-specific responsive adjustments ────────────────────────── */
  @media (max-width: 1024px) {
    .data-table {
      min-width: 750px;
    }
  }

  @media (max-width: 768px) {
    .new-portfolio-container {
      max-width: 100%;
      padding: 0;
    }
    .page-header--new-portfolio .page-header__title {
      font-size: 1.15rem;
    }
    .card--new-portfolio {
      padding: 16px;
    }

    /* Ensure table wrapper allows horizontal scroll on mobile */
    .table-wrap {
      overflow-x: auto;
      -webkit-overflow-scrolling: touch;
      margin: 0 -16px;
      border-radius: 0;
      border-left: none;
      border-right: none;
    }
    .data-table {
      min-width: 700px;
    }
    .holding-ticker {
      font-size: 0.75rem;
    }

    .allocation-donut {
      flex-direction: column;
      align-items: stretch;
    }
    .allocation-donut__chart {
      align-self: center;
    }
    .risk-allocation-gauge {
      flex-direction: column;
      align-items: stretch;
    }
    .risk-allocation-gauge__beta {
      align-self: center;
    }
  }

  @media (max-width: 480px) {
    .table-wrap {
      margin: 0 -12px;
    }
    .data-table {
      min-width: 600px;
      font-size: 0.6rem;
    }
    .data-table th,
    .data-table td {
      padding: 4px 3px;
    }
    .allocation-donut__chart {
      width: 140px;
      height: 140px;
    }
    .risk-allocation-gauge__beta {
      width: 72px;
      height: 72px;
    }
    .risk-allocation-gauge__beta-value {
      font-size: 1.1rem;
    }
  }
`;