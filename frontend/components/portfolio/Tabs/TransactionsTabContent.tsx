import React, { useEffect, useState } from "react";
import { apiClient } from "../../../services/apiClient";

type Tx = { id: string; ticker: string; side: string; quantity: number; price: number; fees: number; total: number; tradeDate: string; notes?: string | null; createdAtUtc: string };
type ListResp = { items: Tx[]; total: number };

export function TransactionsTabContent({ portfolioId, onChanged }: { portfolioId: string; onChanged?: () => void }) {
  const [items, setItems] = useState<Tx[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [form, setForm] = useState({ ticker: "", side: "BUY", quantity: "", price: "", fees: "0", tradeDate: new Date().toISOString().slice(0,10), notes: "" });
  const [formError, setFormError] = useState<string | null>(null);

  async function load() {
    setLoading(true); setError(null);
    try {
      const r = await apiClient.get<ListResp>(`/portfolios/${portfolioId}/transactions?take=100`);
      setItems(r.items ?? []);
    } catch (e: any) {
      setError(e?.message || "Failed to load transactions");
    } finally { setLoading(false); }
  }
  useEffect(() => { load(); }, [portfolioId]);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true); setFormError(null);
    try {
      await apiClient.post(`/portfolios/${portfolioId}/transactions`, {
        ticker: form.ticker.trim().toUpperCase(),
        side: form.side,
        quantity: Number(form.quantity),
        price: Number(form.price),
        fees: Number(form.fees || 0),
        tradeDate: form.tradeDate,
        notes: form.notes || null,
      });
      setForm({ ...form, ticker: "", quantity: "", price: "", fees: "0", notes: "" });
      await load();
      onChanged?.();
    } catch (err: any) {
      const msg = err?.detail?.detail || err?.detail?.message || err?.message || "Failed to record transaction";
      setFormError(String(msg));
    } finally { setBusy(false); }
  }

  async function remove(id: string) {
    if (!confirm("Delete this transaction record? (Holdings are not auto-reversed)")) return;
    try { await apiClient.delete(`/portfolios/${portfolioId}/transactions/${id}`); await load(); onChanged?.(); }
    catch (e: any) { setError(e?.message || "Delete failed"); }
  }

  return (
    <div>
      <div style={{ marginBottom: 16, padding: 16, background: "var(--bg-elevated,#0e1120)", border: "1px solid var(--border-subtle,rgba(255,255,255,0.08))", borderRadius: 12 }}>
        <h4 style={{ margin: "0 0 10px 0", color: "var(--text-primary,#eef0f8)" }}>Record trade</h4>
        <form onSubmit={submit} style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit,minmax(120px,1fr))", gap: 8, alignItems: "end" }}>
          <label style={{ fontSize: 12, color: "var(--text-secondary,#9aa3b2)" }}>Ticker<input value={form.ticker} onChange={e=>setForm({...form,ticker:e.target.value})} required style={inp} /></label>
          <label style={{ fontSize: 12, color: "var(--text-secondary,#9aa3b2)" }}>Side
            <select value={form.side} onChange={e=>setForm({...form,side:e.target.value})} style={inp}>
              <option value="BUY">BUY</option><option value="SELL">SELL</option><option value="DIVIDEND">DIVIDEND</option>
            </select>
          </label>
          <label style={{ fontSize: 12, color: "var(--text-secondary,#9aa3b2)" }}>Qty<input type="number" step="any" min="0" value={form.quantity} onChange={e=>setForm({...form,quantity:e.target.value})} required style={inp} /></label>
          <label style={{ fontSize: 12, color: "var(--text-secondary,#9aa3b2)" }}>Price<input type="number" step="any" min="0" value={form.price} onChange={e=>setForm({...form,price:e.target.value})} required style={inp} /></label>
          <label style={{ fontSize: 12, color: "var(--text-secondary,#9aa3b2)" }}>Fees<input type="number" step="any" min="0" value={form.fees} onChange={e=>setForm({...form,fees:e.target.value})} style={inp} /></label>
          <label style={{ fontSize: 12, color: "var(--text-secondary,#9aa3b2)" }}>Date<input type="date" value={form.tradeDate} onChange={e=>setForm({...form,tradeDate:e.target.value})} required style={inp} /></label>
          <button className="btn btn-primary btn-sm" disabled={busy} type="submit">{busy ? "Saving..." : "Record"}</button>
        </form>
        {formError && <div style={{ marginTop: 8, color: "#fca5a5", fontSize: 13 }}>{formError}</div>}
        <div style={{ marginTop: 8, color: "var(--text-muted,#6b7280)", fontSize: 12 }}>BUY/SELL updates holdings (weighted avg cost). SELL beyond held qty is rejected. No fabricated data.</div>
      </div>

      {loading && <div className="empty-state"><p>Loading transactions…</p></div>}
      {!loading && error && <div className="empty-state"><p style={{color:"#fca5a5"}}>{error}</p></div>}
      {!loading && !error && items.length === 0 && (
        <div className="empty-state"><div className="empty-state__icon">🧾</div><h3>No transactions yet</h3><p>Record a BUY/SELL to build your ledger.</p></div>
      )}
      {!loading && items.length > 0 && (
        <div style={{ overflowX: "auto" }}>
          <table className="data-table">
            <thead><tr><th>Date</th><th>Side</th><th>Ticker</th><th>Qty</th><th>Price</th><th>Fees</th><th>Total</th><th></th></tr></thead>
            <tbody>
              {items.map(t => (
                <tr key={t.id}>
                  <td>{t.tradeDate}</td>
                  <td style={{ color: t.side === "BUY" ? "var(--green-bright,#34d399)" : t.side === "SELL" ? "var(--red-bright,#f87171)" : "var(--text-secondary,#9aa3b2)", fontWeight: 600 }}>{t.side}</td>
                  <td>{t.ticker}</td>
                  <td>{Number(t.quantity).toLocaleString()}</td>
                  <td>${Number(t.price).toFixed(2)}</td>
                  <td>${Number(t.fees).toFixed(2)}</td>
                  <td>${Number(t.total).toFixed(2)}</td>
                  <td><button className="btn btn-secondary btn-sm" onClick={() => remove(t.id)}>Delete</button></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}

const inp: React.CSSProperties = { width: "100%", marginTop: 4, padding: "8px 10px", borderRadius: 8, border: "1px solid var(--border-base, rgba(255,255,255,0.14))", background: "var(--bg-surface,#080b12)", color: "var(--text-primary,#eef0f8)" };
