import React from "react";
import Link from "next/link";
import { safeNumber, safeString, NormalizedPortfolio } from "../../utils/dataAdapter";
import { Sparkline } from "./Sparkline";
import { RiskMeter } from "./RiskMeter";

/* ─── Portfolio card ────────────────────────────────────────────────────── */
export function PortfolioCard({
  p,
  idx,
  onDelete,
  isSubmitting,
}: {
  p: NormalizedPortfolio;
  idx: number;
  onDelete: (id: string) => void;
  isSubmitting: boolean;
}) {
  const totalGainLossPct = safeNumber(p.totalGainLossPct);
  const totalValue = safeNumber(p.totalValue);
  const isPos = totalGainLossPct >= 0;

  const fmtValue = new Intl.NumberFormat("en-US", {
    style: "currency",
    currency: p.currency || "USD",
    notation: "compact",
    maximumFractionDigits: 2,
  }).format(totalValue || 0);

  const riskColors = ["var(--cyan)", "var(--blue)", "var(--violet)"];
  const riskColor = riskColors[idx % riskColors.length];

  return (
    <div className="port-card animate-in" style={{ animationDelay: `${idx * 0.06}s` }}>
      {/* Header row */}
      <div className="port-card__header">
        <div>
          <Link href={`/portfolio?id=${p.id}`} className="port-card__name">
            {safeString(p.name)}
          </Link>
          <div className="port-card__meta">
            <span className="badge badge-neutral">{p.holdingCount || 0} holdings</span>
          </div>
        </div>
        <button
          className="btn btn-danger btn-xs"
          onClick={() => onDelete(p.id)}
          disabled={isSubmitting}
          aria-label="Delete portfolio"
        >
          ✕
        </button>
      </div>

      {/* Sparkline */}
      <div className="port-card__sparkline">
        <Sparkline seed={idx + 3} positive={isPos} />
      </div>

      {/* Value and return */}
      <div className="port-card__financials">
        <div>
          <div className="port-card__value">{fmtValue}</div>
          <div
            className="port-card__return"
            style={{ color: isPos ? "var(--green-bright)" : "var(--red-bright)" }}
          >
            {isPos ? "▲" : "▼"} {Math.abs(totalGainLossPct).toFixed(2)}%
          </div>
        </div>
        <div className="port-card__risk-col">
          <div className="port-card__risk-label">Risk</div>
          <RiskMeter
            value={Math.abs(totalGainLossPct) * 3}
            max={60}
            color={riskColor}
          />
        </div>
      </div>

      {/* Actions */}
      <div className="port-card__actions">
        <Link
          href={`/portfolio?id=${p.id}`}
          className="btn btn-ghost btn-sm"
          style={{ flex: 1, justifyContent: "center" }}
        >
          View
        </Link>
        <Link
          href={`/simulation?portfolioId=${p.id}`}
          className="btn btn-secondary btn-sm"
          style={{ flex: 1, justifyContent: "center" }}
        >
          Simulate
        </Link>
      </div>
    </div>
  );
}