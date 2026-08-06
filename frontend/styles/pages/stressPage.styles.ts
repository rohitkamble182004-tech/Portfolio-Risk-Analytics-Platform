// Extracted verbatim from the inline <style> block that used to live in pages/risk/stress.tsx.
// Only stress-specific styles remain. All shared styles moved to globals.css.

export const stressPageStyles = `
  /* ════════════════════════════════════════════════════════════════════════
     STRESS LAYOUT - Desktop default
     ════════════════════════════════════════════════════════════════════════ */
  .stress-layout {
    display: grid;
    grid-template-columns: 300px 1fr;
    gap: 16px;
    align-items: start;
  }

  .stress-scenarios {
    background: var(--bg-surface);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-xl);
    padding: 18px;
    display: flex;
    flex-direction: column;
    gap: 8px;
    position: sticky;
    top: calc(var(--header-h) + 16px);
  }
  .stress-scenarios__title {
    font-size: 0.68rem;
    text-transform: uppercase;
    letter-spacing: 0.1em;
    color: var(--text-muted);
    font-family: var(--font-mono);
    margin-bottom: 6px;
  }
  .stress-scenarios__list {
    display: flex;
    flex-direction: column;
    gap: 6px;
  }
  .stress-run-btn {
    width: 100%;
    justify-content: center;
    margin-top: 12px;
  }

  /* ── Scenario cards ─────────────────────────────────────────────────────── */
  .scenario-card {
    background: var(--bg-elevated);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-md);
    padding: 10px 14px;
    text-align: left;
    cursor: pointer;
    transition: all 0.15s;
    display: flex;
    flex-direction: column;
    gap: 2px;
    width: 100%;
    font-family: inherit;
    color: inherit;
  }
  .scenario-card:hover {
    border-color: var(--border-base);
  }
  .scenario-card.active {
    border-color: var(--cyan);
    background: rgba(0, 229, 204, 0.05);
  }
  .scenario-card__header {
    display: flex;
    align-items: center;
    gap: 8px;
  }
  .scenario-card__icon { font-size: 1.1rem; }
  .scenario-card__name {
    font-family: var(--font-display);
    font-weight: 600;
    font-size: 0.85rem;
    color: var(--text-primary);
  }
  .scenario-card__desc {
    font-size: 0.72rem;
    color: var(--text-muted);
    margin-left: 28px;
  }
  .scenario-card__impact {
    display: flex;
    justify-content: space-between;
    align-items: center;
    margin-top: 4px;
    padding-top: 4px;
    border-top: 1px solid var(--border-subtle);
  }
  .scenario-card__impact-label {
    font-size: 0.65rem;
    color: var(--text-muted);
    font-family: var(--font-mono);
    text-transform: uppercase;
    letter-spacing: 0.05em;
  }
  .scenario-card__impact-value {
    font-family: var(--font-mono);
    font-size: 0.82rem;
    font-weight: 600;
  }
  .scenario-card__impact-value.negative { color: var(--red-bright); }
  .scenario-card__impact-value.positive { color: var(--green-bright); }

  /* ── Results area ───────────────────────────────────────────────────────── */
  .stress-results {
    display: flex;
    flex-direction: column;
    min-height: 400px;
  }
  .stress-placeholder {
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    min-height: 300px;
    background: var(--bg-surface);
    border: 1px dashed var(--border-base);
    border-radius: var(--r-xl);
    padding: 24px;
    text-align: center;
  }
  .stress-placeholder p {
    color: var(--text-muted);
    font-size: 0.85rem;
    margin-top: 12px;
  }

  /* ── Result card ────────────────────────────────────────────────────────── */
  .stress-result {
    background: var(--bg-surface);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-xl);
    padding: 20px;
    display: flex;
    flex-direction: column;
    gap: 16px;
  }
  .stress-result__header {
    display: flex;
    justify-content: space-between;
    align-items: center;
    flex-wrap: wrap;
    gap: 8px;
  }
  .stress-result__header h3 {
    font-family: var(--font-display);
    font-size: 1rem;
    font-weight: 600;
    margin: 0;
    color: var(--text-primary);
  }
  .stress-result__grid {
    display: grid;
    grid-template-columns: repeat(3, 1fr);
    gap: 12px;
  }
  .stress-result__stat {
    background: var(--bg-elevated);
    padding: 12px 16px;
    border-radius: var(--r-md);
  }
  .stress-result__label {
    font-size: 0.68rem;
    text-transform: uppercase;
    letter-spacing: 0.05em;
    color: var(--text-muted);
    font-family: var(--font-mono);
  }
  .stress-result__value {
    font-family: var(--font-mono);
    font-size: 1.1rem;
    font-weight: 500;
    margin-top: 2px;
    color: var(--text-primary);
  }
  .stress-result__chart {
    margin-top: 4px;
  }

  /* ── Stress-specific responsive adjustments ─────────────────────────────── */
  @media (max-width: 1024px) {
    .stress-layout {
      grid-template-columns: 1fr;
    }
    .stress-scenarios {
      position: static;
    }
    .stress-scenarios__list {
      display: grid;
      grid-template-columns: repeat(2, 1fr);
      gap: 8px;
    }
    .stress-result__grid {
      grid-template-columns: repeat(3, 1fr);
    }
  }

  @media (max-width: 768px) {
    .stress-layout {
      grid-template-columns: 1fr;
    }
    .stress-scenarios {
      position: static;
    }
    .stress-scenarios__list {
      display: grid;
      grid-template-columns: repeat(2, 1fr);
      gap: 8px;
    }
    .stress-result__grid {
      grid-template-columns: repeat(3, 1fr);
    }
  }

  @media (max-width: 480px) {
    .stress-scenarios {
      padding: 14px;
    }
    .stress-scenarios__list {
      grid-template-columns: 1fr;
    }
    .stress-result {
      padding: 14px;
    }
    .stress-result__grid {
      grid-template-columns: 1fr;
    }
    .stress-result__stat {
      padding: 10px 12px;
    }
    .stress-result__value {
      font-size: 1rem;
    }
    .stress-placeholder {
      min-height: 200px;
    }
    .scenario-card {
      padding: 8px 12px;
    }
  }
`;