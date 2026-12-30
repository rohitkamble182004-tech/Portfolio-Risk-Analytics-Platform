// Phase4F Risk history UI — surfaces GET /portfolios/{portfolioId}/risk-history(+/{id}) via apiClient.

import React, { useCallback, useEffect, useMemo, useState } from "react";
import type { NextPage } from "next";
import Head from "next/head";
import { AppShell } from "../components/Layout/AppShell";
import { usePortfolioList } from "../hooks/usePortfolio";
import { riskHistoryApi, RiskHistoryItem, RiskHistoryPage as Page } from "../services/riskHistoryApi";
import { ApiClientError } from "../services/apiClient";

const CALCULATION_TYPES = ["", "risk_metrics", "simulation"];
const METHODS = ["", "historical", "parametric", "monte_carlo"];
const STATUSES = ["", "completed", "failed"];

const fmt = (iso: string) => { try { return new Date(iso).toLocaleString(); } catch { return iso; } };

const RiskHistoryPageView: NextPage = () => {
  const { portfolios, isLoading: portfoliosLoading } = usePortfolioList();
  const portfolioList = useMemo(() => (Array.isArray(portfolios) ? portfolios : []), [portfolios]);
  const [portfolioId, setPortfolioId] = useState<string>("");
  const [method, setMethod] = useState("");
  const [status, setStatus] = useState("");
  const [calculationType, setCalculationType] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [page, setPage] = useState(1);
  const [pageSize] = useState(50);
  const [result, setResult] = useState<Page | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [correlationId, setCorrelationId] = useState<string | null>(null);
  const [detail, setDetail] = useState<RiskHistoryItem | null>(null);

  const selectedPortfolioId = portfolioId || portfolioList[0]?.id || "";

  const load = useCallback(async () => {
    if (!selectedPortfolioId) { setResult(null); return; }
    setLoading(true); setError(null);
    try {
      const data = await riskHistoryApi.list(selectedPortfolioId, {
        method: method || undefined,
        status: status || undefined,
        calculationType: calculationType || undefined,
        from: from ? new Date(from).toISOString() : undefined,
        to: to ? new Date(to).toISOString() : undefined,
        page, pageSize,
        sortBy: "createdAtUtc", sortDirection: "desc",
      });
      setResult(data);
    } catch (err: any) {
      const apiErr = err as ApiClientError & { correlationId?: string };
      setError(apiErr?.detail && typeof apiErr.detail === "string" ? apiErr.detail : apiErr?.message ?? "Failed to load risk history.");
      setCorrelationId(apiErr?.correlationId ?? null);
      setResult(null);
    } finally { setLoading(false); }
  }, [selectedPortfolioId, method, status, calculationType, from, to, page, pageSize]);

  useEffect(() => { void load(); }, [load]);

  const openDetail = async (item: RiskHistoryItem) => {
    try { setDetail(await riskHistoryApi.get(selectedPortfolioId, item.riskHistoryId)); }
    catch (err: any) { setError(err?.message ?? "Failed to load risk history detail."); }
  };

  return (
    <>
      <Head><title>Risk History — RiskLens</title></Head>
      <AppShell active="var" headerCenter="Risk History">
        <div className="page-header">
          <div>
            <h1 className="page-header__title">Risk History</h1>
            <p className="page-header__sub">Durable immutable risk calculation + simulation history</p>
          </div>
        </div>

        <div style={{ display: "flex", gap: 12, flexWrap: "wrap", marginBottom: 16 }}>
          <label>Portfolio
            <select value={selectedPortfolioId} onChange={(e) => { setPortfolioId(e.target.value); setPage(1); }} disabled={portfoliosLoading}>
              {portfolioList.length === 0 && <option value="">No portfolios</option>}
              {portfolioList.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
            </select>
          </label>
          <label>Method
            <select value={method} onChange={(e) => { setMethod(e.target.value); setPage(1); }}>
              {METHODS.map((m) => <option key={m} value={m}>{m || "All"}</option>)}
            </select>
          </label>
          <label>Status
            <select value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }}>
              {STATUSES.map((s) => <option key={s} value={s}>{s || "All"}</option>)}
            </select>
          </label>
          <label>Calculation type
            <select value={calculationType} onChange={(e) => { setCalculationType(e.target.value); setPage(1); }}>
              {CALCULATION_TYPES.map((c) => <option key={c} value={c}>{c || "All"}</option>)}
            </select>
          </label>
          <label>From <input type="date" value={from} onChange={(e) => { setFrom(e.target.value); setPage(1); }} /></label>
          <label>To <input type="date" value={to} onChange={(e) => { setTo(e.target.value); setPage(1); }} /></label>
        </div>

        {error && <div className="empty-state" role="alert">{error}{correlationId ? ` (correlation: ${correlationId})` : ""}</div>}
        {loading ? <div className="empty-state">Loading…</div>
          : !result || result.items.length === 0 ? <div className="empty-state"><h3>No risk history</h3><p>Completed calculations appear here.</p></div>
          : (
            <table style={{ width: "100%", borderCollapse: "collapse" }}>
              <thead><tr><th>Completed</th><th>Type</th><th>Method</th><th>Status</th><th>Duration</th><th>Warnings</th><th>Snapshot</th></tr></thead>
              <tbody>
                {result.items.map((item) => (
                  <tr key={item.riskHistoryId} onClick={() => void openDetail(item)} style={{ cursor: "pointer" }}>
                    <td>{fmt(item.completedAtUtc)}</td>
                    <td>{item.calculationType}</td>
                    <td>{item.method}</td>
                    <td>{item.status}</td>
                    <td>{item.durationMs} ms</td>
                    <td>{(item.warnings ?? []).length}</td>
                    <td><button type="button" onClick={(e) => { e.stopPropagation(); void openDetail(item); }}>View</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}

        {result && result.totalPages > 1 && (
          <div style={{ marginTop: 12, display: "flex", gap: 8 }}>
            <button type="button" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>Previous</button>
            <span>Page {result.page} / {result.totalPages} ({result.totalCount})</span>
            <button type="button" disabled={page >= result.totalPages} onClick={() => setPage((p) => p + 1)}>Next</button>
          </div>
        )}

        {detail && (
          <div style={{ marginTop: 24 }}>
            <h2>Detail</h2>
            <button type="button" onClick={() => setDetail(null)}>Close</button>
            <pre style={{ whiteSpace: "pre-wrap", maxHeight: 400, overflow: "auto" }}>{JSON.stringify(detail, null, 2)}</pre>
          </div>
        )}
      </AppShell>
    </>
  );
};

export default RiskHistoryPageView;
