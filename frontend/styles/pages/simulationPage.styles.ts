// Extracted verbatim from the inline <style dangerouslySetInnerHTML> block that used to live in pages/simulation.tsx.
// Only simulation-specific styles remain. All shared styles moved to globals.css.

export const simulationPageStyles = `
  /* ── Simulation layout ──────────────────────────────────────────────────── */
  .sim-layout {
    display: grid;
    grid-template-columns: 270px 1fr;
    gap: 14px;
    align-items: start;
  }

  .sim-controls {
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
  .sim-controls__title {
    font-size: 0.68rem;
    text-transform: uppercase;
    letter-spacing: 0.1em;
    color: var(--text-muted);
    font-family: var(--font-mono);
  }

  .sim-results {
    display: flex;
    flex-direction: column;
    min-height: 400px;
  }

  .sim-running {
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    min-height: 400px;
    background: var(--bg-surface);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-xl);
    gap: 12px;
    text-align: center;
  }
  .sim-running__dots { display: flex; gap: 6px; }
  .sim-running__dot {
    width: 8px;
    height: 8px;
    border-radius: 50%;
    background: var(--cyan);
    animation: dotBounce 0.8s ease-in-out infinite alternate;
  }
  @keyframes dotBounce {
    from { transform: translateY(0); opacity: 0.3; }
    to   { transform: translateY(-10px); opacity: 1; }
  }

  .sim-placeholder {
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    min-height: 400px;
    background: var(--bg-surface);
    border: 1px dashed var(--border-base);
    border-radius: var(--r-xl);
  }

  /* ── Simulation-specific responsive adjustments ────────────────────────── */
  @media (max-width: 1024px) {
    .sim-layout {
      grid-template-columns: 1fr;
    }
    .sim-controls {
      position: static;
    }
  }

  @media (max-width: 768px) {
    .sim-selector-bar {
      flex-direction: column;
      align-items: stretch;
    }
    .sim-selector-bar .form-select {
      max-width: none;
    }
  }

  @media (max-width: 480px) {
    .sim-results .grid-2 {
      grid-template-columns: 1fr;
    }
  }
`;