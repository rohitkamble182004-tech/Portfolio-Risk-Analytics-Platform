import React, { useMemo } from "react";
import type { AdvancedMetric, AdvancedRiskResponse } from "../../../types/advancedRisk";

interface Props {
  data: AdvancedRiskResponse | null;
  isLoading: boolean;
  error: string | null;
  onRun: () => void;
}

function badgeSource(source: string) {
  const s = (source || "").toLowerCase();
  if (s.includes("finnhub")) return { label: "Finnhub", tone: "#1d6f42" };
  if (s.includes("yfinance")) return { label: "yfinance (beta)", tone: "#9a6700" };
  return { label: source || "unknown", tone: "#57606a" };
}

function formatValue(v: number, unit: string) {
  if (!Number.isFinite(v)) return "—";
  if (unit === "fraction") return `${(v * 100).toFixed(2)}%`;
  if (unit === "ratio") return v.toFixed(4);
  if (unit === "periods") return `${v.toFixed(0)} periods`;
  return v.toFixed(4);
}

function tooltip(m: AdvancedMetric) {
  return [
    `Method: ${m.method || "n/a"}`,
    `Window: ${m.dataWindowStart || "?"} -> ${m.dataWindowEnd || "?"}`,
    `Frequency: ${m.frequency || "n/a"} (${m.annualization || "n/a"})`,
    m.confidence != null ? `Confidence: ${(m.confidence * 100).toFixed(0)}%` : null,
    `Source: ${m.dataSource || "n/a"}`,
    `Status: ${m.status}${m.reason ? ` (${m.reason})` : ""}`,
  ].filter(Boolean).join("\n");
}

function MetricTile({ metric }: { metric: AdvancedMetric }) {
  const unavailable = metric.status !== "ok" || metric.value === null || metric.value === undefined;
  const display = unavailable ? `Not available — ${metric.reason || "missing input"}` : formatValue(metric.value as number, metric.unit);
  return (
    <div className="adv-metric" title={tooltip(metric)}>
      <div className="adv-metric__name">{metric.name.replace(/_/g, " ")}{metric.symbol ? <span className="adv-sym"> · {metric.symbol}</span> : null}</div>
      <div className={`adv-metric__value ${unavailable ? "is-na" : ""}`}>{display}</div>
      <div className="adv-metric__meta">{metric.method}</div>
    </div>
  );
}

function CorrelationHeatmap({ metrics }: { metrics: AdvancedMetric[] }) {
  const pairMetrics = metrics.filter((m) => m.name === "correlation_pair" && m.symbol?.includes("|"));
  const mean = metrics.find((m) => m.name === "correlation_matrix");
  const symbolSet = new Set<string>();
  pairMetrics.forEach((m) => { const [a, b] = (m.symbol || "").split("|"); if (a) symbolSet.add(a); if (b) symbolSet.add(b); });
  const symbols = Array.from(symbolSet);
  if (symbols.length < 2 || pairMetrics.length === 0) {
    if (!mean) return null;
    return <div className="adv-note" title={tooltip(mean)}>Correlation matrix average: {mean.value != null ? mean.value.toFixed(4) : "n/a"} (pairwise matrix not available).</div>;
  }
  const n = symbols.length;
  const matrix: (number | null)[][] = Array.from({ length: n }, () => Array(n).fill(null));
  for (const m of pairMetrics) {
    const [a, b] = (m.symbol || "").split("|");
    const i = symbols.indexOf(a); const j = symbols.indexOf(b);
    if (i >= 0 && j >= 0) matrix[i][j] = m.value;
  }
  const color = (v: number | null) => {
    if (v == null || !Number.isFinite(v)) return "rgba(255,255,255,0.04)";
    const x = Math.max(-1, Math.min(1, v));
    if (x >= 0) return `rgba(34,197,94,${0.12 + x * 0.55})`;
    return `rgba(239,68,68,${0.12 + Math.abs(x) * 0.55})`;
  };
  return (
    <div className="adv-heatmap-wrap">
      <div className="adv-section-title">Correlation matrix ({n}x{n})</div>
      <div className="adv-heatmap" style={{ gridTemplateColumns: `90px repeat(${n}, minmax(64px, 1fr))` }}>
        <div />
        {symbols.map((s) => <div key={`h-${s}`} className="adv-heatmap__hdr" title={s}>{s}</div>)}
        {symbols.map((row, i) => (
          <React.Fragment key={row}>
            <div className="adv-heatmap__rowhdr" title={row}>{row}</div>
            {symbols.map((col, j) => {
              const v = matrix[i][j];
              const title = `${row} vs ${col}: ${v == null ? "n/a" : v.toFixed(4)}\nMethod: pearson_pairwise\nSource: ${mean?.dataSource || "n/a"}`;
              return <div key={`${row}-${col}`} className="adv-heatmap__cell" style={{ background: color(v) }} title={title}>{v == null ? "—" : v.toFixed(2)}</div>;
            })}
          </React.Fragment>
        ))}
      </div>
      <div className="adv-note" style={{marginTop:8}} title={mean ? tooltip(mean) : undefined}>Scale: -1 (red) to +1 (green). Values from engine pairwise Pearson correlation.</div>
    </div>
  );
}

function ComponentVarBars({ metrics }: { metrics: AdvancedMetric[] }) {
  const items = metrics.filter((m) => m.name === "component_var").sort((a, b) => Math.abs((b.value ?? 0)) - Math.abs((a.value ?? 0)));
  if (items.length === 0) return null;
  const max = Math.max(...items.map((m) => Math.abs(m.value ?? 0)), 1e-9);
  return (
    <div className="adv-bars-wrap">
      <div className="adv-section-title">Risk contribution (component VaR)</div>
      {items.map((m) => {
        const unavailable = m.status !== "ok" || m.value == null;
        return (
          <div key={`${m.symbol}-${m.name}`} className="adv-bar-row" title={tooltip(m)}>
            <div className="adv-bar-label">{m.symbol || "portfolio"}</div>
            <div className="adv-bar-track">{!unavailable && <div className="adv-bar-fill" style={{ width: `${(Math.abs(m.value as number) / max) * 100}%` }} />}</div>
            <div className="adv-bar-val">{unavailable ? `N/A: ${m.reason || "missing"}` : formatValue(m.value as number, m.unit)}</div>
          </div>
        );
      })}
    </div>
  );
}

export const AdvancedRiskPanel: React.FC<Props> = ({ data, isLoading, error, onRun }) => {
  const groups = useMemo(() => {
    const ms = data?.metrics ?? [];
    const pick = (names: string[]) => ms.filter((m) => names.includes(m.name));
    return {
      core: pick(["return_annualized", "volatility_annualized", "sharpe_ratio", "sortino_ratio", "max_drawdown", "beta", "alpha"]),
      var: ms.filter((m) => m.name.startsWith("var_")),
      cvar: ms.filter((m) => m.name.startsWith("cvar_")),
      concentration: pick(["concentration_hhi", "concentration_top3", "diversification_ratio", "tracking_error", "information_ratio", "treynor_ratio"]),
      asset: ms.filter((m) => ["asset_volatility_annualized", "asset_max_drawdown", "crypto_tail_ratio_p95_p50", "crypto_excess_kurtosis", "bond_duration", "bond_modified_duration", "bond_convexity", "etf_tracking_error", "etf_overlap_flag", "forex_volatility_annualized", "commodity_volatility_annualized", "commodity_roll_risk_note", "reit_rate_sensitivity_note", "equity_beta_note"].includes(m.name)),
    };
  }, [data]);

  const source = badgeSource(data?.source || "");
  return (
    <div className="adv-panel">
      <div className="adv-panel__header">
        <div>
          <h3 className="adv-panel__title">Advanced risk (M4 engine)</h3>
          <p className="adv-panel__sub">Traceable metrics from the authoritative Python risk engine. Hover any metric for methodology.</p>
        </div>
        <div className="adv-panel__actions">
          {data && <span className="adv-source-badge" style={{ borderColor: source.tone, color: source.tone }} title={`Data source: ${data.source}. Delayed/EOD data is not labeled live.`}>● {source.label}</span>}
          <button className="btn btn-primary btn-sm" onClick={onRun} disabled={isLoading}>{isLoading ? "Calculating…" : "Run advanced analysis"}</button>
        </div>
      </div>

      {error && <div className="adv-error" role="alert"><strong>Could not load advanced metrics.</strong> {error} <button className="btn btn-ghost btn-xs" onClick={onRun} style={{ marginLeft: 8 }}>Retry</button></div>}
      {isLoading && <div className="adv-loading">{Array.from({ length: 8 }).map((_, i) => <div key={i} className="adv-skeleton" />)}</div>}
      {!isLoading && !error && !data && <div className="adv-empty">Run advanced analysis to see volatility, Sharpe/Sortino, drawdown, VaR/CVaR (95/99, all methods), beta/alpha, concentration, risk contribution and methodology traceability.</div>}

      {data && !isLoading && (
        <>
          {data.warnings?.length > 0 && <div className="adv-warn">Warnings: {data.warnings.join(" · ")}</div>}
          <div className="adv-section-title">Core metrics</div>
          <div className="adv-grid">{groups.core.map((m, i) => <MetricTile key={`${m.name}-${m.symbol}-${i}`} metric={m} />)}</div>
          <div className="adv-section-title">Value at Risk (95/99, all methods)</div>
          <div className="adv-grid">{groups.var.map((m, i) => <MetricTile key={`${m.name}-${m.confidence}-${i}`} metric={m} />)}</div>
          <div className="adv-section-title">CVaR / Expected Shortfall (95/99, all methods)</div>
          <div className="adv-grid">{groups.cvar.map((m, i) => <MetricTile key={`${m.name}-${m.confidence}-${i}`} metric={m} />)}</div>
          <div className="adv-section-title">Concentration &amp; benchmark</div>
          <div className="adv-grid">{groups.concentration.map((m, i) => <MetricTile key={`${m.name}-${m.symbol}-${i}`} metric={m} />)}</div>
          <ComponentVarBars metrics={data.metrics} />
          <CorrelationHeatmap metrics={data.metrics} />
          {groups.asset.length > 0 && (<><div className="adv-section-title">Asset-class diagnostics</div><div className="adv-grid">{groups.asset.map((m, i) => <MetricTile key={`${m.name}-${m.symbol}-${i}`} metric={m} />)}</div></>)}
          <div className="adv-footnote">Methodology: {data.methodology} · Window: {data.dataWindowStart} → {data.dataWindowEnd} · Source: {data.source}. Unavailable metrics show a reason and are never shown as zero.</div>
        </>
      )}

      <style>{`
        .adv-panel{margin-top:24px;background:var(--bg-surface,#080b12);border:1px solid var(--border-subtle,rgba(255,255,255,0.08));border-radius:12px;padding:20px}
        .adv-panel__header{display:flex;justify-content:space-between;gap:16px;align-items:flex-start;flex-wrap:wrap;margin-bottom:16px}
        .adv-panel__title{margin:0;font-size:18px;color:var(--text-primary,#eef0f8)}
        .adv-panel__sub{margin:4px 0 0;color:var(--text-secondary,#9aa3b2);font-size:13px}
        .adv-panel__actions{display:flex;gap:10px;align-items:center;flex-wrap:wrap}
        .adv-source-badge{border:1px solid;border-radius:999px;padding:4px 10px;font-size:12px;font-weight:600;background:transparent}
        .adv-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(180px,1fr));gap:12px;margin-bottom:16px}
        .adv-metric{border:1px solid var(--border-subtle,rgba(255,255,255,0.08));border-radius:10px;padding:12px;background:var(--bg-elevated,#0e1120);min-width:0}
        .adv-metric__name{font-size:12px;color:var(--text-secondary,#9aa3b2);text-transform:capitalize;margin-bottom:6px}
        .adv-sym{color:var(--text-muted,#6b7280)}
        .adv-metric__value{font-size:18px;font-weight:700;color:var(--text-primary,#eef0f8);line-height:1.2;word-break:break-word}
        .adv-metric__value.is-na{font-size:12px;font-weight:500;color:#f0c36a}
        .adv-metric__meta{font-size:11px;color:var(--text-muted,#6b7280);margin-top:6px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
        .adv-section-title{font-size:13px;font-weight:700;color:var(--text-primary,#eef0f8);margin:14px 0 10px}
        .adv-error{background:rgba(180,35,24,0.12);border:1px solid rgba(248,113,113,0.35);color:#fca5a5;padding:12px;border-radius:8px;margin-bottom:12px}
        .adv-warn{background:rgba(210,153,34,0.12);border:1px solid rgba(210,153,34,0.35);color:#f2cc60;padding:10px 12px;border-radius:8px;margin-bottom:12px;font-size:13px}
        .adv-empty,.adv-note{color:var(--text-secondary,#9aa3b2);padding:16px;border:1px dashed var(--border-base,rgba(255,255,255,0.14));border-radius:8px;margin-bottom:12px;background:var(--bg-elevated,#0e1120)}
        .adv-loading{display:grid;grid-template-columns:repeat(auto-fit,minmax(180px,1fr));gap:12px}
        .adv-skeleton{height:84px;border-radius:10px;background:linear-gradient(90deg,#141828 25%,#1c2230 37%,#141828 63%);background-size:400% 100%;animation:adv-sh 1.2s infinite}
        @keyframes adv-sh{0%{background-position:100% 0}100%{background-position:0 0}}
        .adv-bars-wrap{margin:12px 0 16px}
        .adv-bar-row{display:grid;grid-template-columns:90px 1fr minmax(90px,140px);gap:10px;align-items:center;margin:8px 0}
        .adv-bar-label{font-size:12px;color:var(--text-secondary,#9aa3b2);overflow:hidden;text-overflow:ellipsis}
        .adv-bar-track{height:10px;background:rgba(255,255,255,0.08);border-radius:999px;overflow:hidden}
        .adv-bar-fill{height:100%;background:#3b82f6;border-radius:999px}
        .adv-bar-val{font-size:12px;color:var(--text-primary,#eef0f8);text-align:right}
        .adv-heatmap-wrap{margin:12px 0 16px;overflow:auto}
        .adv-heatmap{display:grid;gap:4px;min-width:320px;align-items:stretch}
        .adv-heatmap__hdr,.adv-heatmap__rowhdr{font-size:11px;color:var(--text-secondary,#9aa3b2);padding:6px;font-weight:600;overflow:hidden;text-overflow:ellipsis}
        .adv-heatmap__cell{font-size:11px;padding:8px 4px;text-align:center;border-radius:4px;color:var(--text-primary,#eef0f8);border:1px solid rgba(255,255,255,0.06)}
        .adv-footnote{margin-top:14px;font-size:12px;color:var(--text-muted,#6b7280)}
        @media (max-width:700px){.adv-bar-row{grid-template-columns:70px 1fr 80px}.adv-panel{padding:14px}}
      `}</style>
    </div>
  );
};
