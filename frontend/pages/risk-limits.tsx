// Phase4F Risk limits + breaches UI — CRUD + breach review.
// Permissions: `risklimits.read` (view) + `risklimits.manage` (CRUD); backend authoritative.

import React, { useCallback, useEffect, useMemo, useState } from "react";
import type { NextPage } from "next";
import Head from "next/head";
import { AppShell } from "../components/Layout/AppShell";
import { usePortfolioList } from "../hooks/usePortfolio";
import { usePermissions } from "../hooks/usePermissions";
import {
  riskLimitsApi,
  RiskLimit,
  RiskLimitBreach,
  RiskLimitType,
  RiskComparisonOperator,
  RiskSeverity,
  RiskLimitScope,
  RISK_LIMIT_MANAGE_PERMISSION,
  RISK_LIMIT_READ_PERMISSION,
  CreateRiskLimitRequest,
  RiskLimitBreachPage,
  RiskLimitPage,
} from "../services/riskLimitsApi";
import { ApiClientError } from "../services/apiClient";

const LIMIT_TYPES: RiskLimitType[] = ["var","cvar","volatility","concentration","drawdown","exposure","custom"];
const OPERATORS: RiskComparisonOperator[] = ["GreaterThan","GreaterThanOrEqual","LessThan","LessThanOrEqual","Equal","NotEqual"];
const SEVERITIES: RiskSeverity[] = ["info","warning","critical"];
const SCOPES: RiskLimitScope[] = ["portfolio","organization"];

interface FormState {
  name: string;
  scope: RiskLimitScope;
  limitType: RiskLimitType;
  metric: string;
  threshold: string;
  comparisonOperator: RiskComparisonOperator;
  severity: RiskSeverity;
  enabled: boolean;
  effectiveFromUtc: string;
  effectiveToUtc: string;
  description: string;
}

const emptyForm = (): FormState => ({
  name: "", scope: "portfolio", limitType: "var", metric: "", threshold: "0",
  comparisonOperator: "GreaterThan", severity: "warning", enabled: true,
  effectiveFromUtc: "", effectiveToUtc: "", description: "",
});

const safeErr = (err: any): string => {
  const apiErr = err as ApiClientError;
  if (apiErr?.detail && typeof apiErr.detail === "string") return apiErr.detail;
  return apiErr?.message ?? (apiErr as any)?.title ?? "Request failed.";
};

const RiskLimitsPageView: NextPage = () => {
  const { portfolios, isLoading: portfoliosLoading } = usePortfolioList();
  const portfolioList = useMemo(() => (Array.isArray(portfolios) ? portfolios : []), [portfolios]);
  const { has, loading: permLoading } = usePermissions();
  const canRead = has(RISK_LIMIT_READ_PERMISSION);
  const canManage = has(RISK_LIMIT_MANAGE_PERMISSION);

  const [portfolioId, setPortfolioId] = useState<string>("");
  const selectedPortfolioId = portfolioId || portfolioList[0]?.id || "";

  const [limits, setLimits] = useState<RiskLimitPage | null>(null);
  const [breaches, setBreaches] = useState<RiskLimitBreachPage | null>(null);
  const [page, setPage] = useState(1);
  const [pageSize] = useState(50);
  const [enabledFilter, setEnabledFilter] = useState<string>("");
  const [severityFilter, setSeverityFilter] = useState<string>("");
  const [limitTypeFilter, setLimitTypeFilter] = useState<string>("");
  const [error, setError] = useState<string | null>(null);
  const [correlationId, setCorrelationId] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const [form, setForm] = useState<FormState>(emptyForm());
  const [editingId, setEditingId] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const load = useCallback(async () => {
    if (!selectedPortfolioId) return;
    setLoading(true); setError(null);
    try {
      const [limitsPage, breachesPage] = await Promise.all([
        riskLimitsApi.list(selectedPortfolioId, {
          enabled: enabledFilter === "" ? undefined : enabledFilter === "true",
          severity: (severityFilter || undefined) as RiskSeverity | undefined,
          limitType: (limitTypeFilter || undefined) as RiskLimitType | undefined,
          page, pageSize,
        }),
        riskLimitsApi.breaches(selectedPortfolioId, { page, pageSize, severity: severityFilter || undefined, limitType: limitTypeFilter || undefined }),
      ]);
      setLimits(limitsPage);
      setBreaches(breachesPage);
    } catch (err: any) {
      setError(safeErr(err));
      setCorrelationId(((err as any)?.correlationId) ?? null);
    } finally { setLoading(false); }
  }, [selectedPortfolioId, enabledFilter, severityFilter, limitTypeFilter, page, pageSize]);

  useEffect(() => { void load(); }, [load]);

  const resetForm = () => { setForm(emptyForm()); setEditingId(null); };

  const beginEdit = (limit: RiskLimit) => {
    setEditingId(limit.riskLimitId);
    setForm({
      name: limit.name,
      scope: limit.scope,
      limitType: limit.limitType,
      metric: limit.metric ?? "",
      threshold: String(limit.threshold ?? 0),
      comparisonOperator: limit.comparisonOperator,
      severity: limit.severity,
      enabled: limit.enabled,
      effectiveFromUtc: limit.effectiveFromUtc ? limit.effectiveFromUtc.slice(0, 10) : "",
      effectiveToUtc: limit.effectiveToUtc ? limit.effectiveToUtc.slice(0, 10) : "",
      description: limit.description ?? "",
    });
  };

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedPortfolioId) { setError("Select a portfolio."); return; }
    if (!canManage) { setError("You do not have permission to manage risk limits."); return; }
    const threshold = Number(form.threshold);
    if (!Number.isFinite(threshold)) { setError("Threshold must be a number."); return; }
    setSubmitting(true); setError(null);
    const body: CreateRiskLimitRequest = {
      name: form.name,
      scope: form.scope,
      limitType: form.limitType,
      metric: form.metric || undefined,
      threshold,
      comparisonOperator: form.comparisonOperator,
      severity: form.severity,
      enabled: form.enabled,
      effectiveFromUtc: form.effectiveFromUtc ? new Date(form.effectiveFromUtc).toISOString() : null,
      effectiveToUtc: form.effectiveToUtc ? new Date(form.effectiveToUtc).toISOString() : null,
      description: form.description || null,
    };
    try {
      if (editingId) await riskLimitsApi.update(selectedPortfolioId, editingId, body);
      else await riskLimitsApi.create(selectedPortfolioId, body);
      resetForm();
      await load();
    } catch (err: any) {
      setError(safeErr(err));
      setCorrelationId(((err as any)?.correlationId) ?? null);
    } finally { setSubmitting(false); }
  };

  const remove = async (limit: RiskLimit) => {
    if (!canManage) { setError("You do not have permission to manage risk limits."); return; }
    try { await riskLimitsApi.remove(selectedPortfolioId, limit.riskLimitId); await load(); }
    catch (err: any) { setError(safeErr(err)); }
  };

  return (
    <>
      <Head><title>Risk Limits — RiskLens</title></Head>
      <AppShell active="var" headerCenter="Risk Limits">
        <div className="page-header">
          <div>
            <h1 className="page-header__title">Risk Limits</h1>
            <p className="page-header__sub">Portfolio + organization limits, breach review, safe monitoring-ready events</p>
          </div>
        </div>

        <div style={{ display: "flex", gap: 12, flexWrap: "wrap", marginBottom: 16 }}>
          <label>Portfolio
            <select value={selectedPortfolioId} onChange={(e) => { setPortfolioId(e.target.value); setPage(1); }} disabled={portfoliosLoading}>
              {portfolioList.length === 0 && <option value="">No portfolios</option>}
              {portfolioList.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
            </select>
          </label>
          <label>Enabled
            <select value={enabledFilter} onChange={(e) => { setEnabledFilter(e.target.value); setPage(1); }}>
              <option value="">All</option><option value="true">Enabled</option><option value="false">Disabled</option>
            </select>
          </label>
          <label>Severity
            <select value={severityFilter} onChange={(e) => { setSeverityFilter(e.target.value); setPage(1); }}>
              <option value="">All</option>{SEVERITIES.map((s) => <option key={s} value={s}>{s}</option>)}
            </select>
          </label>
          <label>Limit type
            <select value={limitTypeFilter} onChange={(e) => { setLimitTypeFilter(e.target.value); setPage(1); }}>
              <option value="">All</option>{LIMIT_TYPES.map((t) => <option key={t} value={t}>{t}</option>)}
            </select>
          </label>
        </div>

        {permLoading ? null : !canRead ? <div className="empty-state">You need <code>risklimits.read</code> to view risk limits.</div>
          : loading ? <div className="empty-state">Loading…</div>
          : null}

        {error && <div className="empty-state" role="alert">{error}{correlationId ? ` (correlation: ${correlationId})` : ""}</div>}

        {canManage && (
          <form onSubmit={submit} style={{ marginBottom: 24 }}>
            <h2>{editingId ? "Edit risk limit" : "Create risk limit"}</h2>
            <div style={{ display: "grid", gap: 8, gridTemplateColumns: "repeat(auto-fit,minmax(180px,1fr))" }}>
              <label>Name <input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} required /></label>
              <label>Scope
                <select value={form.scope} onChange={(e) => setForm({ ...form, scope: e.target.value as RiskLimitScope })}>
                  {SCOPES.map((s) => <option key={s} value={s}>{s}</option>)}
                </select>
              </label>
              <label>Limit type
                <select value={form.limitType} onChange={(e) => setForm({ ...form, limitType: e.target.value as RiskLimitType })}>
                  {LIMIT_TYPES.map((t) => <option key={t} value={t}>{t}</option>)}
                </select>
              </label>
              <label>Metric <input value={form.metric} onChange={(e) => setForm({ ...form, metric: e.target.value })} placeholder="e.g. varDollar" /></label>
              <label>Threshold <input type="number" value={form.threshold} onChange={(e) => setForm({ ...form, threshold: e.target.value })} required /></label>
              <label>Operator
                <select value={form.comparisonOperator} onChange={(e) => setForm({ ...form, comparisonOperator: e.target.value as RiskComparisonOperator })}>
                  {OPERATORS.map((o) => <option key={o} value={o}>{o}</option>)}
                </select>
              </label>
              <label>Severity
                <select value={form.severity} onChange={(e) => setForm({ ...form, severity: e.target.value as RiskSeverity })}>
                  {SEVERITIES.map((s) => <option key={s} value={s}>{s}</option>)}
                </select>
              </label>
              <label>Enabled <input type="checkbox" checked={form.enabled} onChange={(e) => setForm({ ...form, enabled: e.target.checked })} /></label>
              <label>Effective from <input type="date" value={form.effectiveFromUtc} onChange={(e) => setForm({ ...form, effectiveFromUtc: e.target.value })} /></label>
              <label>Effective to <input type="date" value={form.effectiveToUtc} onChange={(e) => setForm({ ...form, effectiveToUtc: e.target.value })} /></label>
              <label>Description <input value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} /></label>
            </div>
            <div style={{ marginTop: 12, display: "flex", gap: 8 }}>
              <button type="submit" disabled={submitting}>{submitting ? "Saving…" : editingId ? "Update" : "Create"}</button>
              {editingId && <button type="button" onClick={resetForm}>Cancel edit</button>}
            </div>
          </form>
        )}
        {!permLoading && canRead && !canManage && <div className="empty-state" style={{ marginBottom: 16 }}>You have read access; <code>risklimits.manage</code> is required to create/update/delete.</div>}

        <h2>Risk limits</h2>
        {limits && limits.items.length === 0 ? <div className="empty-state">No risk limits.</div>
          : (
            <table style={{ width: "100%", borderCollapse: "collapse", marginBottom: 24 }}>
              <thead><tr><th>Name</th><th>Scope</th><th>Type</th><th>Metric</th><th>Threshold</th><th>Op</th><th>Severity</th><th>Enabled</th>{canManage && <th>Actions</th>}</tr></thead>
              <tbody>
                {(limits?.items ?? []).map((limit) => (
                  <tr key={limit.riskLimitId}>
                    <td>{limit.name}</td><td>{limit.scope}</td><td>{limit.limitType}</td><td>{limit.metric}</td>
                    <td>{limit.threshold}</td><td>{limit.comparisonOperator}</td><td>{limit.severity}</td><td>{limit.enabled ? "yes" : "no"}</td>
                    {canManage && <td><button type="button" onClick={() => beginEdit(limit)}>Edit</button> <button type="button" onClick={() => void remove(limit)}>Delete</button></td>}
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        {limits && limits.totalPages > 1 && (
          <div style={{ marginBottom: 24, display: "flex", gap: 8 }}>
            <button type="button" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>Previous</button>
            <span>Page {limits.page} / {limits.totalPages} ({limits.totalCount})</span>
            <button type="button" disabled={page >= limits.totalPages} onClick={() => setPage((p) => p + 1)}>Next</button>
          </div>
        )}

        <h2>Breaches</h2>
        {(breaches?.items ?? []).length === 0 ? <div className="empty-state">No breaches.</div>
          : (
            <table style={{ width: "100%", borderCollapse: "collapse" }}>
              <thead><tr><th>Occurred</th><th>Limit</th><th>Type</th><th>Metric</th><th>Actual</th><th>Threshold</th><th>Severity</th><th>Safe message</th></tr></thead>
              <tbody>
                {(breaches?.items ?? []).map((breach: RiskLimitBreach) => (
                  <tr key={breach.breachId}>
                    <td>{new Date(breach.occurredAtUtc).toLocaleString()}</td>
                    <td>{breach.limitName}</td><td>{breach.limitType}</td><td>{breach.metric}</td>
                    <td>{breach.actualValue}</td><td>{breach.threshold}</td><td>{breach.severity}</td><td>{breach.safeMessage}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        {breaches && breaches.totalPages > 1 && (
          <div style={{ marginTop: 12, display: "flex", gap: 8 }}>
            <button type="button" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>Previous</button>
            <span>Page {breaches.page} / {breaches.totalPages} ({breaches.totalCount})</span>
            <button type="button" disabled={page >= breaches.totalPages} onClick={() => setPage((p) => p + 1)}>Next</button>
          </div>
        )}
      </AppShell>
    </>
  );
};

export default RiskLimitsPageView;