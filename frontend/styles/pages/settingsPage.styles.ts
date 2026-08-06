// Extracted verbatim from the inline <style> block that used to live in pages/settings.tsx.
// Only settings-specific styles remain. All shared styles moved to globals.css.

export const settingsPageStyles = `
  /* ── Settings container ─────────────────────────────────────────────────── */
  .settings-container {
    max-width: 720px;
    display: flex;
    flex-direction: column;
    gap: 20px;
  }

  /* ── Section cards ──────────────────────────────────────────────────────── */
  .settings-section {
    background: var(--bg-surface);
    border: 1px solid var(--border-subtle);
    border-radius: var(--r-xl);
    padding: 20px;
  }
  .settings-section__title {
    font-family: var(--font-display);
    font-weight: 600;
    font-size: 0.95rem;
    color: var(--text-primary);
  }
  .settings-section__desc {
    font-size: 0.78rem;
    color: var(--text-muted);
    margin-top: 2px;
    margin-bottom: 12px;
  }

  /* ── Setting row ────────────────────────────────────────────────────────── */
  .setting-row {
    display: flex;
    justify-content: space-between;
    align-items: center;
    padding: 10px 0;
    border-bottom: 1px solid var(--border-subtle);
  }
  .setting-row:last-child {
    border-bottom: none;
  }
  .setting-row__info {
    flex: 1;
    margin-right: 16px;
    min-width: 0;
  }
  .setting-row__label {
    font-size: 0.85rem;
    font-weight: 500;
    color: var(--text-primary);
  }
  .setting-row__description {
    font-size: 0.72rem;
    color: var(--text-muted);
    margin-top: 1px;
  }
  .setting-row__control {
    flex-shrink: 0;
    min-width: 160px;
  }

  /* ── Actions bar ────────────────────────────────────────────────────────── */
  .settings-actions {
    display: flex;
    gap: 8px;
    padding-top: 16px;
    border-top: 1px solid var(--border-subtle);
  }

  /* ── Loading spinner container ──────────────────────────────────────────── */
  .settings-loading__spinner {
    display: flex;
    justify-content: center;
    padding: 40px 0;
  }

  /* ── Settings-specific responsive adjustments ───────────────────────────── */
  @media (max-width: 1024px) {
    .settings-container {
      max-width: 100%;
    }
  }

  @media (max-width: 768px) {
    .settings-container {
      max-width: 100%;
    }
  }

  /* Small tablet: stack setting rows */
  @media (max-width: 640px) {
    .setting-row {
      flex-direction: column;
      align-items: stretch;
      gap: 10px;
      padding: 14px 0;
    }
    .setting-row__info {
      margin-right: 0;
    }
    .setting-row__control {
      min-width: unset;
      width: 100%;
    }
    .setting-row__control .form-select,
    .setting-row__control .btn-group {
      width: 100%;
    }
    .setting-row__control .btn-group .btn {
      flex: 1;
    }
    .settings-section {
      padding: 16px;
    }
    .settings-actions {
      flex-direction: column;
    }
    .settings-actions .btn {
      width: 100%;
      justify-content: center;
    }
  }

  @media (max-width: 480px) {
    .settings-section {
      padding: 14px;
      border-radius: var(--r-lg);
    }
    .settings-section__title {
      font-size: 0.9rem;
    }
    .setting-row__label {
      font-size: 0.82rem;
    }
    .setting-row__description {
      font-size: 0.7rem;
    }
    .setting-row {
      padding: 12px 0;
    }
  }
`;