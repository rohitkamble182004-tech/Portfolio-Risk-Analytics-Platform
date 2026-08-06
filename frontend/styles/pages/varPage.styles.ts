// Extracted verbatim from the inline <style> block that used to live in pages/risk/var.tsx.
// Only VaR-specific styles remain. All shared styles moved to globals.css.

export const varPageStyles = `
  /* ════════════════════════════════════════════════════════════════════════
     VAR LAYOUT - Desktop default
     ════════════════════════════════════════════════════════════════════════ */
  .var-layout {
    display: grid;
    grid-template-columns: 280px 1fr;
    gap: 16px;
    align-items: start;
  }

  .var-controls {
    background: var(--bg-surface);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-xl);
    padding: 18px;
    display: flex;
    flex-direction: column;
    gap: 14px;
    position: sticky;
    top: calc(var(--header-h) + 16px);
  }
  .var-controls__title {
    font-size: 0.68rem;
    text-transform: uppercase;
    letter-spacing: 0.1em;
    color: var(--text-muted);
    font-family: var(--font-mono);
  }

  .var-grid {
    display: grid;
    grid-template-columns: repeat(4, 1fr);
    gap: 12px;
  }
  .var-metrics-grid {
    display: grid;
    grid-template-columns: repeat(4, 1fr);
    gap: 12px;
  }

  /* ── Risk metric cards ──────────────────────────────────────────────────── */
  .risk-metric-card {
    background: var(--bg-surface);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-lg);
    padding: 16px;
    transition: border-color 0.18s, transform 0.18s;
  }
  .risk-metric-card:hover {
    border-color: var(--border-base);
    transform: translateY(-1px);
  }
  .risk-metric-card__label {
    font-size: 0.68rem;
    text-transform: uppercase;
    letter-spacing: 0.07em;
    color: var(--text-muted);
    font-family: var(--font-mono);
    display: flex;
    align-items: center;
    gap: 4px;
  }
  .risk-metric-card__tooltip {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    width: 16px;
    height: 16px;
    border-radius: 50%;
    background: var(--bg-elevated);
    border: 1px solid var(--border-base);
    font-size: 0.6rem;
    color: var(--text-muted);
    cursor: help;
  }
  .risk-metric-card__value {
    font-family: var(--font-mono);
    font-size: 1.4rem;
    font-weight: 500;
    color: var(--text-primary);
    margin-top: 4px;
  }
  .risk-metric-card__sub {
    font-size: 0.72rem;
    color: var(--text-muted);
    font-family: var(--font-mono);
    margin-top: 2px;
  }

  /* ── Method selector ────────────────────────────────────────────────────── */
  .method-selector {
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .method-selector__label {
    font-size: 0.72rem;
    color: var(--text-muted);
    font-family: var(--font-mono);
    text-transform: uppercase;
    letter-spacing: 0.07em;
  }
  .method-selector__options {
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .method-selector__option {
    background: var(--bg-elevated);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-md);
    padding: 8px 12px;
    text-align: left;
    font-size: 0.78rem;
    font-family: var(--font-mono);
    color: var(--text-secondary);
    cursor: pointer;
    transition: all 0.15s;
    display: flex;
    flex-direction: column;
  }
  .method-selector__option:hover {
    border-color: var(--border-base);
    color: var(--text-primary);
  }
  .method-selector__option.active {
    border-color: var(--cyan);
    color: var(--text-primary);
    background: rgba(0, 229, 204, 0.05);
  }
  .method-selector__desc {
    font-size: 0.68rem;
    color: var(--text-muted);
    font-weight: 400;
  }

  /* ── VaR-specific components ────────────────────────────────────────────── */
  .var-run-btn {
    width: 100%;
    justify-content: center;
    margin-top: 8px;
  }
  .var-results {
    display: flex;
    flex-direction: column;
    min-height: 400px;
  }
  .var-results__inner {
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .var-loading {
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    min-height: 300px;
    background: var(--bg-surface);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-xl);
    gap: 16px;
    text-align: center;
    padding: 24px;
  }
  .var-loading p {
    color: var(--text-muted);
    font-size: 0.85rem;
    margin: 0;
  }
  .method-badges {
    display: flex;
    gap: 12px;
    flex-wrap: wrap;
    margin-top: 8px;
  }
  .method-desc {
    color: var(--text-muted);
    font-size: 0.78rem;
    margin-top: 8px;
    margin-bottom: 0;
    line-height: 1.5;
  }
  .selector-meta {
    font-size: 0.78rem;
    color: var(--text-muted);
    font-family: var(--font-mono);
  }

  /* ── VaR-specific responsive adjustments ────────────────────────────────── */
  @media (max-width: 1024px) {
    .var-grid,
    .var-metrics-grid {
      grid-template-columns: repeat(2, 1fr);
    }
  }

  @media (max-width: 768px) {
    .var-layout {
      grid-template-columns: 1fr;
    }
    .var-controls {
      position: static;
      display: grid;
      grid-template-columns: repeat(2, 1fr);
      gap: 12px;
    }
    .var-controls__title {
      grid-column: 1 / -1;
    }
    .var-run-btn {
      grid-column: 1 / -1;
      margin-top: 0;
    }
    .var-grid,
    .var-metrics-grid {
      grid-template-columns: repeat(2, 1fr);
    }
  }

  @media (max-width: 480px) {
    .var-controls {
      grid-template-columns: 1fr;
      padding: 14px;
    }
    .var-grid,
    .var-metrics-grid {
      grid-template-columns: 1fr;
    }
    .risk-metric-card {
      padding: 12px;
    }
    .risk-metric-card__value {
      font-size: 1.15rem;
    }
    .method-badges {
      gap: 6px;
    }
    .var-loading {
      min-height: 200px;
    }
    .btn-group .btn {
      padding: 4px 6px;
      font-size: 0.68rem;
    }
    .var-controls .form-group {
      margin-bottom: 0;
    }
    .selector-meta {
      width: 100%;
      font-size: 0.72rem;
    }
  }
`;