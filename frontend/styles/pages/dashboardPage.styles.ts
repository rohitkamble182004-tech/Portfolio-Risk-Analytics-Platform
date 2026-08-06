// Extracted verbatim from the inline <style dangerouslySetInnerHTML> block that used to live in pages/index.tsx.
// Only dashboard-specific styles remain. All shared styles moved to globals.css.

export const dashboardPageStyles = `
  /* ── Ticker bar ─────────────────────────────────────────────────────────── */
  .ticker-bar {
    background: var(--bg-surface);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-xl);
    padding: 10px 16px;
    margin-bottom: 16px;
    overflow: hidden;
  }
  .ticker-bar__inner {
    display: flex;
    align-items: center;
    gap: 0;
    overflow-x: auto;
    scrollbar-width: none;
    -ms-overflow-style: none;
  }
  .ticker-bar__inner::-webkit-scrollbar { display: none; }
  .ticker-bar__item {
    display: flex;
    align-items: center;
    gap: 6px;
    padding: 4px 14px;
    border-right: 1px solid var(--border-subtle);
    font-family: var(--font-mono);
    font-size: 0.72rem;
    white-space: nowrap;
    flex-shrink: 0;
  }
  .ticker-bar__item:first-child { padding-left: 0; }
  .ticker-bar__item:last-child { border-right: none; padding-right: 0; }
  .ticker-bar__label { color: var(--text-muted); }
  .ticker-bar__val { color: var(--text-primary); font-weight: 500; }
  .ticker-bar__delta { font-size: 0.68rem; }

  /* ── Dashboard stat grid (uses globals .stat-grid--loose) ─────────────── */
  /* Note: .stat-grid, .stat-card, .stat-card__label, .stat-card__value,
     .stat-card__sub, .stat-card__delta are now in globals.css.
     Use .stat-grid--loose for the dashboard's loose grid variant. */

  /* ── Portfolio section header ──────────────────────────────────────────── */
  .port-section { margin-top: 8px; }
  .port-section__header {
    display: flex;
    justify-content: space-between;
    align-items: center;
    margin-bottom: 14px;
    flex-wrap: wrap;
    gap: 8px;
  }
  .port-section__title {
    font-size: 0.78rem;
    font-weight: 600;
    text-transform: uppercase;
    letter-spacing: 0.09em;
    color: var(--text-muted);
    font-family: var(--font-mono);
    margin: 0;
  }
  .port-section__count {
    font-size: 0.75rem;
    color: var(--text-muted);
    font-family: var(--font-mono);
  }

  /* ── Port grid & cards ────────────────────────────────────────────────── */
  .port-grid {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(280px, 1fr));
    gap: 12px;
  }
  .port-card {
    background: var(--bg-surface);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-xl);
    padding: 18px;
    display: flex;
    flex-direction: column;
    gap: 8px;
    transition: border-color 0.18s, transform 0.18s;
    cursor: default;
  }
  .port-card:hover {
    border-color: var(--border-base);
    transform: translateY(-2px);
  }
  .port-card__header {
    display: flex;
    justify-content: space-between;
    align-items: flex-start;
  }
  .port-card__name {
    font-family: var(--font-display);
    font-weight: 700;
    font-size: 1rem;
    color: var(--text-primary);
    text-decoration: none;
    display: block;
    margin-bottom: 4px;
    transition: color 0.15s;
  }
  .port-card__name:hover { color: var(--cyan); }
  .port-card__sparkline { margin: 8px -4px; }
  .port-card__financials {
    display: flex;
    justify-content: space-between;
    align-items: flex-end;
    gap: 12px;
  }
  .port-card__value {
    font-family: var(--font-mono);
    font-size: 1.3rem;
    font-weight: 500;
    color: var(--text-primary);
    letter-spacing: -0.02em;
  }
  .port-card__return {
    font-family: var(--font-mono);
    font-size: 0.82rem;
    font-weight: 500;
    margin-top: 2px;
  }
  .port-card__risk-col {
    flex: 1;
    max-width: 100px;
  }
  .port-card__risk-label {
    font-size: 0.65rem;
    color: var(--text-muted);
    font-family: var(--font-mono);
    text-transform: uppercase;
    letter-spacing: 0.07em;
    margin-bottom: 4px;
    text-align: right;
  }
  .port-card__actions {
    display: flex;
    gap: 6px;
    padding-top: 10px;
    border-top: 1px solid var(--border-subtle);
    margin-top: 2px;
  }

  /* ── Risk meter ───────────────────────────────────────────────────────── */
  .risk-meter-track {
    height: 4px;
    background: var(--bg-elevated);
    border-radius: 99px;
    overflow: hidden;
  }
  .risk-meter-fill {
    height: 100%;
    border-radius: 99px;
    transition: width 0.6s cubic-bezier(.4,0,.2,1);
  }

  /* ── Dashboard-specific responsive adjustments ─────────────────────────── */
  @media (max-width: 1024px) {
    .port-grid {
      grid-template-columns: repeat(auto-fill, minmax(240px, 1fr));
    }
    .ticker-bar__item {
      padding: 4px 10px;
      font-size: 0.68rem;
    }
  }

  @media (max-width: 768px) {
    .ticker-bar__inner {
      overflow-x: auto;
      -webkit-overflow-scrolling: touch;
    }
  }

  @media (max-width: 480px) {
    .port-grid { grid-template-columns: 1fr; }
    .port-card__financials {
      flex-direction: column;
      align-items: flex-start;
      gap: 10px;
    }
    .port-card__risk-col {
      max-width: none;
      width: 100%;
    }
    .ticker-bar__item {
      padding: 4px 8px;
    }
  }
`;