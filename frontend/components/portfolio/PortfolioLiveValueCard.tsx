import React, { useEffect, useMemo, useState } from "react";
import { HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import { apiClient } from "../../services/apiClient";
import { authApi } from "../../services/authApi";
import { marketOrigin } from "../../services/marketApi";

type ValuationState = {
  marketValue: number | null;
  unrealizedPnl: number | null;
  asOfUtc?: string | null;
  delayed: boolean;
  freshness: "live" | "delayed" | "unknown";
  priceSource?: string | null;
  quoteAsset?: string | null;
  quoteNote?: string | null;
};

type RiskFreshness = {
  asOfUtc?: string | null;
  isStale: boolean;
  freshnessLabel: string;
  source?: string | null;
};

function fmtMoney(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) return "—";
  return value.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}

const SILENCE_DOWN_MS = 45_000;
const POLL_MS = 15_000;

export default function PortfolioLiveValueCard({ portfolioId }: { portfolioId: string }) {
  const [valuation, setValuation] = useState<ValuationState | null>(null);
  const [risk, setRisk] = useState<RiskFreshness | null>(null);
  const [status, setStatus] = useState<"connecting" | "connected" | "reconnecting" | "disconnected">("connecting");
  const [hubSilent, setHubSilent] = useState(false);

  useEffect(() => {
    let cancelled = false;
    let lastMessageAt = 0;
    const base = process.env.NEXT_PUBLIC_API_BASE_URL ?? apiClient.getBaseURL() ?? "";
    const origin = (() => { try { return new URL(base, window.location.origin).origin; } catch { return window.location.origin; } })();
    const hubUrl = process.env.NEXT_PUBLIC_PORTFOLIO_HUB_URL ?? `${origin}/hubs/portfolio`;

    const applyValuation = (data: any) => {
      if (!data?.valuation) return;
      const f = data.valuation.freshness === "delayed" ? "delayed" : data.valuation.freshness === "live" ? "live" : "unknown";
      setValuation({
        marketValue: typeof data.valuation.marketValue === "number" ? data.valuation.marketValue : null,
        unrealizedPnl: typeof data.valuation.unrealizedPnl === "number" ? data.valuation.unrealizedPnl : null,
        asOfUtc: data.valuation.asOfUtc ?? null,
        delayed: Boolean(data.valuation.delayed),
        freshness: f,
        priceSource: data.valuation.priceSource ?? null,
        quoteAsset: data.valuation.quoteAsset ?? null,
        quoteNote: data.valuation.quoteNote ?? null,
      });
      if (data?.risk) {
        setRisk({ asOfUtc: data.risk.asOfUtc, isStale: Boolean(data.risk.isStale), freshnessLabel: String(data.risk.freshnessLabel ?? "unknown"), source: data.risk.source });
      }
    };

    const fetchSnapshot = async () => {
      try {
        const data: any = await apiClient.get(`/api/v1/portfolios/${portfolioId}/valuation`);
        if (!cancelled) applyValuation(data);
      } catch {
        // keep last known snapshot
      }
    };

    void fetchSnapshot();

    const conn = new HubConnectionBuilder()
      .withUrl(hubUrl, { accessTokenFactory: () => authApi.getToken() ?? "" })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    conn.onreconnecting(() => { if (!cancelled) setStatus("reconnecting"); });
    conn.onreconnected(async () => { if (!cancelled) { setStatus("connected"); try { await conn.invoke("SubscribePortfolio", portfolioId); } catch { /* noop */ } } });
    conn.onclose(() => { if (!cancelled) setStatus("disconnected"); });
    conn.on("portfolioValue", (payload: any) => {
      if (cancelled || !payload) return;
      lastMessageAt = Date.now();
      setHubSilent(false);
      const f = payload.freshness === "live" ? "live" : payload.freshness === "delayed" ? "delayed" : "unknown";
      setValuation({
        marketValue: typeof payload.marketValue === "number" ? payload.marketValue : null,
        unrealizedPnl: typeof payload.unrealizedPnl === "number" ? payload.unrealizedPnl : null,
        asOfUtc: payload.asOfUtc ?? payload.valuationAsOfUtc ?? null,
        delayed: Boolean(payload.delayed),
        freshness: f,
        priceSource: payload.priceSource ?? null,
        quoteAsset: payload.quoteAsset ?? null,
        quoteNote: payload.quoteNote ?? null,
      });
      setRisk((prev) => prev ? { ...prev, isStale: true, freshnessLabel: prev.asOfUtc ? "stale" : prev.freshnessLabel } : prev);
    });
    conn.on("portfolioRiskFreshness", (payload: any) => {
      if (cancelled || !payload) return;
      setRisk({
        asOfUtc: payload.riskAsOfUtc ?? payload.asOfUtc,
        isStale: Boolean(payload.isStale),
        freshnessLabel: String(payload.freshnessLabel ?? "computed"),
        source: payload.source,
      });
    });

    const silenceTimer = window.setInterval(() => {
      if (cancelled) return;
      if (conn.state !== HubConnectionState.Connected) return;
      if (lastMessageAt === 0) return;
      if (Date.now() - lastMessageAt > SILENCE_DOWN_MS) {
        setHubSilent(true);
        void fetchSnapshot();
      }
    }, POLL_MS);

    const pollTimer = window.setInterval(() => {
      if (cancelled) return;
      if (conn.state !== HubConnectionState.Connected) void fetchSnapshot();
    }, POLL_MS);

    (async () => {
      try {
        setStatus("connecting");
        await conn.start();
        if (cancelled) return;
        lastMessageAt = Date.now();
        setStatus("connected");
        await conn.invoke("SubscribePortfolio", portfolioId);
      } catch {
        if (!cancelled) setStatus("disconnected");
      }
    })();

    return () => {
      cancelled = true;
      window.clearInterval(silenceTimer);
      window.clearInterval(pollTimer);
      void conn.invoke("UnsubscribePortfolio", portfolioId).catch(() => undefined).finally(() => { void conn.stop(); });
    };
  }, [portfolioId]);

  const riskStale = useMemo(() => {
    if (!risk) return false;
    if (risk.isStale) return true;
    if (!risk.asOfUtc || !valuation?.asOfUtc) return false;
    return new Date(valuation.asOfUtc).getTime() > new Date(risk.asOfUtc).getTime();
  }, [risk, valuation?.asOfUtc]);

  const noPrice = !valuation || valuation.freshness === "unknown";
  const effectiveStatus = (status === "connected" && hubSilent) ? "disconnected" : status;
  const badge = effectiveStatus === "reconnecting" ? "Reconnecting"
    : effectiveStatus === "connecting" ? "Connecting"
    : effectiveStatus === "disconnected" ? "Down"
    : noPrice ? "No price"
    : (valuation.delayed ? "Delayed" : "Live");
  const badgeClass = badge.toLowerCase().replace(/ /g, "-");
  const riskLabel = !risk?.asOfUtc
    ? "risk not computed"
    : `risk as of ${new Date(risk.asOfUtc).toLocaleTimeString()}${riskStale ? " (stale vs valuation)" : ""}`;

  return (
    <div data-testid="portfolio-live-value-card" className="card" style={{ marginBottom: 16 }}>
      <div style={{ display: "flex", justifyContent: "space-between", gap: 12, flexWrap: "wrap", alignItems: "center" }}>
        <div>
          <div style={{ fontSize: 12, color: "#94a3b8" }}>Live valuation (separate from risk)</div>
          <div style={{ fontSize: 24, fontWeight: 700 }} data-testid="live-market-value">
            {valuation && valuation.marketValue !== null ? `$${fmtMoney(valuation.marketValue)}` : "—"}
          </div>
          <div data-testid="live-pnl" style={{ color: (valuation?.unrealizedPnl ?? 0) >= 0 ? "#22c55e" : "#ef4444" }}>
            P&L {valuation && valuation.unrealizedPnl !== null ? `$${fmtMoney(valuation.unrealizedPnl)}` : "—"}
          </div>
        </div>
        <div style={{ textAlign: "right" }}>
          <span data-testid="valuation-freshness-badge" className={`market-badge market-badge--${badgeClass}`}>{badge}</span>
          <div data-testid="valuation-asof" style={{ fontSize: 12, color: "#94a3b8", marginTop: 6 }}>
            {valuation?.asOfUtc ? `prices as of ${new Date(valuation.asOfUtc).toLocaleTimeString()}` : "no price yet"}
          </div>
          {valuation?.quoteAsset ? (
            <div data-testid="valuation-quote-asset" style={{ fontSize: 12, color: "#f59e0b", marginTop: 4 }} title={valuation.quoteNote ?? undefined}>
              priced in {valuation.quoteAsset}{valuation.quoteAsset === "USDT" ? " (not USD)" : ""}
            </div>
          ) : null}
          <div data-testid="risk-asof" style={{ fontSize: 12, marginTop: 4, color: riskStale ? "#fde68a" : "#94a3b8" }}>
            {riskLabel}
          </div>
          <button
            type="button"
            className="btn btn-secondary btn-sm"
            style={{ marginTop: 8 }}
            onClick={async () => {
              try {
                const data: any = await apiClient.post(`/api/v1/portfolios/${portfolioId}/risk/recalculate`, {});
                setRisk({ asOfUtc: data?.riskAsOfUtc, isStale: false, freshnessLabel: "computed", source: data?.source });
              } catch {
                // leave previous risk freshness visible
              }
            }}
          >
            Recalculate risk
          </button>
        </div>
      </div>
      <div style={{ fontSize: 11, color: "#64748b", marginTop: 8 }}>
        Valuation updates on debounced price events; risk recalculates on timer/explicit request (never per tick). {valuation?.delayed ? "Prices are delayed (not live)." : ""}
      </div>
    </div>
  );
}
