import React, { useState } from "react";
import { apiClient } from "../../services/apiClient";

type AskResponse = {
  agent?: string;
  provider?: string;
  model?: string;
  dataScope?: string;
  answer?: string;
  toolResults?: Array<{ name: string; output: unknown }>;
};

export function AiInsightsPanel({ portfolioId }: { portfolioId: string }) {
  const [question, setQuestion] = useState("what are my biggest risks?");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [resp, setResp] = useState<AskResponse | null>(null);
  const [reportBusy, setReportBusy] = useState(false);

  async function onAsk() {
    setLoading(true);
    setError(null);
    try {
      const data = await apiClient.post<AskResponse>("/ai/ask", {
        question,
        portfolioId,
        dataScope: "synthetic",
      });
      setResp(data);
    } catch (e: any) {
      const msg = e?.detail?.message || e?.message || "AI request failed";
      setError(String(msg));
      setResp(null);
    } finally {
      setLoading(false);
    }
  }

  async function onReport() {
    setReportBusy(true);
    setError(null);
    try {
      const token = typeof window !== "undefined" ? localStorage.getItem("risklens_token") : null;
      const res = await fetch((process.env.NEXT_PUBLIC_API_BASE_URL ?? "") + "/ai/report", {
        method: "POST",
        headers: { "Content-Type": "application/json", ...(token ? { Authorization: `Bearer ${token}` } : {}) },
        body: JSON.stringify({ portfolioId, dataScope: "synthetic" }),
      });
      if (!res.ok) {
        const txt = await res.text().catch(() => "");
        throw new Error(`Report failed (${res.status})${txt ? ": " + txt.slice(0, 160) : ""}`);
      }
      const b = await res.blob();
      const url = URL.createObjectURL(b);
      const a = document.createElement("a");
      a.href = url;
      a.download = "portfolio-risk-report.md";
      a.click();
      URL.revokeObjectURL(url);
    } catch (e: any) {
      setError(String(e?.message || "Report failed"));
    } finally {
      setReportBusy(false);
    }
  }

  return (
    <div style={{ marginTop: 24, background: "var(--bg-surface, #080b12)", border: "1px solid var(--border-subtle, rgba(255,255,255,0.08))", borderRadius: 12, padding: 20 }}>
      <h3 style={{ marginTop: 0, marginBottom: 6, color: "var(--text-primary, #eef0f8)" }}>AI Insights</h3>
      <p style={{ color: "var(--text-secondary, #9aa3b2)", marginTop: 0, fontSize: 13, lineHeight: 1.5 }}>
        Grounded in your portfolio/risk tool outputs. AI can be wrong — verify numbers against the risk cards. <span style={{ opacity: 0.8 }}>(scope: synthetic)</span>
      </p>
      <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
        <input
          value={question}
          onChange={(e) => setQuestion(e.target.value)}
          placeholder="Ask about your portfolio risks..."
          style={{ flex: 1, minWidth: 220, padding: "10px 12px", borderRadius: 8, border: "1px solid var(--border-base, rgba(255,255,255,0.14))", background: "var(--bg-elevated, #0e1120)", color: "var(--text-primary, #eef0f8)", outline: "none" }}
        />
        <button className="btn btn-primary btn-sm" onClick={onAsk} disabled={loading || !question.trim()}>
          {loading ? "Asking..." : "Ask"}
        </button>
        <button className="btn btn-secondary btn-sm" onClick={onReport} disabled={reportBusy}>
          {reportBusy ? "Generating..." : "Generate report"}
        </button>
      </div>

      {error && (
        <div style={{ marginTop: 12, padding: 12, borderRadius: 8, background: "rgba(180,35,24,0.12)", color: "#fca5a5", border: "1px solid rgba(248,113,113,0.35)" }}>
          {error}
        </div>
      )}

      {resp && (
        <div style={{ marginTop: 12, padding: 14, borderRadius: 8, background: "var(--bg-elevated, #0e1120)", border: "1px solid var(--border-subtle, rgba(255,255,255,0.08))" }}>
          <div style={{ fontSize: 12, color: "var(--text-secondary, #9aa3b2)", marginBottom: 8 }}>
            Agent: <strong style={{ color: "var(--text-primary, #eef0f8)" }}>{resp.agent || "—"}</strong> · Provider: <strong style={{ color: "var(--text-primary, #eef0f8)" }}>{resp.provider || "—"}</strong> · Model: <strong style={{ color: "var(--text-primary, #eef0f8)" }}>{resp.model || "—"}</strong>
          </div>
          <div style={{ whiteSpace: "pre-wrap", lineHeight: 1.6, color: "var(--text-primary, #eef0f8)", fontSize: 14 }}>{resp.answer || "(no answer)"}</div>
        </div>
      )}
    </div>
  );
}
