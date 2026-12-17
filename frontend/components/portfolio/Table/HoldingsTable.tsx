import React from "react";
import { safeNumber } from "../../../utils/dataAdapter";

/* ─── Holdings table ────────────────────────────────────────────────────── */
export function HoldingsTable({
  holdings,
  onRemove,
}: {
  holdings: any[];
  onRemove: (id: string) => void;
}) {
  const fmt = (n: number, currency = "USD") =>
    new Intl.NumberFormat("en-US", { style: "currency", currency }).format(safeNumber(n));

  return (
    <div className="table-wrap">
      <table className="data-table">
        <thead>
          <tr>
            <th>Ticker</th>
            <th>Name</th>
            <th>Asset Class</th>
            <th className="col-right">Qty</th>
            <th className="col-right">Avg Cost (orig)</th>
            <th className="col-right">Price</th>
            <th className="col-right">Mkt Value (base)</th>
            <th className="col-right">Weight</th>
            <th className="col-right">P&amp;L</th>
            <th className="col-right">Return</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          {Array.isArray(holdings) && holdings.map((h) => {
            const gainLoss = safeNumber(h.gainLoss);
            const isPos = gainLoss >= 0;
            return (
              <tr key={h.id}>
                <td>
                  <span className="holding-ticker">{h.ticker || "—"}</span>
                </td>
                <td className="holding-name">{h.name || "—"}</td>
                <td>
                  <span className={`badge badge-${h.assetClass === "equity" ? "blue" : h.assetClass === "bond" ? "green" : "violet"}`}>
                    {h.assetClass || "—"}
                  </span>
                </td>
                <td className="col-right col-mono">
                  {safeNumber(h.quantity).toLocaleString()}
                </td>
                <td className="col-right col-mono">{fmt(safeNumber(h.avgCost), h.currency || "USD")} <span style={{color:'var(--text-muted)',fontSize:'0.7rem'}}>{h.currency || 'USD'}</span></td>
                <td className="col-right col-mono">{fmt(safeNumber(h.currentPrice), h.currency || "USD")}</td>
                <td className="col-right col-mono" style={{ fontWeight: 500 }}>
                  {fmt(safeNumber(h.marketValue), "USD")}
                  {h.currency && h.currency !== 'USD' && <div style={{color:'var(--text-muted)',fontSize:'0.68rem'}}>orig {h.currency}</div>}
                </td>
                <td className="col-right col-mono" style={{ color: "var(--text-secondary)" }}>
                  {(safeNumber(h.weight) * 100).toFixed(1)}%
                </td>
                <td
                  className="col-right col-mono"
                  style={{ color: isPos ? "var(--green-bright)" : "var(--red-bright)" }}
                >
                  {isPos ? "+" : ""}
                  {fmt(gainLoss)}
                </td>
                <td className="col-right col-mono">
                  <span
                    className={`badge ${isPos ? "badge-green" : "badge-red"}`}
                    style={{ fontSize: "0.68rem" }}
                  >
                    {isPos ? "▲" : "▼"} {Math.abs(safeNumber(h.gainLossPct)).toFixed(2)}%
                  </span>
                </td>
                <td>
                  <button className="btn btn-danger btn-xs" onClick={() => onRemove(h.id)}>
                    ✕
                  </button>
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}