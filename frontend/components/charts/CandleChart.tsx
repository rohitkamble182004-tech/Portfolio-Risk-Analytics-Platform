import React, { useEffect, useRef, useState } from "react";
import {
  IMarketHubClient,
  MarketApiClient,
  MarketCandle,
  MarketCandleEvent,
  MarketInterval,
  MARKET_INTERVALS,
  SignalRMarketHub,
  marketApi,
} from "../../services/marketApi";
import {
  applyCandleEvent,
  deriveBadgeState,
  deriveMarketSession,
  eventToCandle,
} from "./chartTypes";
import { ICandleChartRenderer, LightweightChartRenderer } from "./lightweightChartRenderer";

export interface CandleChartProps {
  symbol: string;
  interval: MarketInterval;
  onIntervalChange?: (interval: MarketInterval) => void;
  hub?: IMarketHubClient;
  api?: MarketApiClient;
  rendererFactory?: (container: HTMLElement) => ICandleChartRenderer;
}

export default function CandleChart({
  symbol,
  interval,
  onIntervalChange,
  hub,
  api,
  rendererFactory,
}: CandleChartProps) {
  const [candles, setCandles] = useState<MarketCandle[]>([]);
  const [phase, setPhase] = useState<"connecting" | "ready" | "insufficient_data">("connecting");
  const [hubState, setHubState] = useState<"connecting" | "connected" | "reconnecting" | "disconnected">("connecting");
  const [delayedFlag, setDelayedFlag] = useState<boolean | undefined>(undefined);
  const [streamDown, setStreamDown] = useState(false);
  const [gap, setGap] = useState(false);
  const [source, setSource] = useState<string | undefined>(undefined);
  const [reason, setReason] = useState<string | undefined>(undefined);
  const [fieldError, setFieldError] = useState<string | undefined>(undefined);
  const [, setSessionTick] = useState(0);

  const containerRef = useRef<HTMLDivElement | null>(null);
  const rendererRef = useRef<ICandleChartRenderer | null>(null);
  const candlesRef = useRef<MarketCandle[]>([]);
  const activeHubRef = useRef<IMarketHubClient | null>(null);

  useEffect(() => {
    const timer = setInterval(() => setSessionTick((t) => t + 1), 60_000);
    return () => clearInterval(timer);
  }, []);

  useEffect(() => {
    let cancelled = false;
    const activeApi = api ?? marketApi;
    const activeHub = hub ?? new SignalRMarketHub();
    activeHubRef.current = activeHub;
    setPhase("connecting");
    setGap(false);
    setStreamDown(false);
    setReason(undefined);
    setFieldError(undefined);
    candlesRef.current = [];
    setCandles([]);

    const render = (items: MarketCandle[]) => {
      if (!containerRef.current) return;
      if (!rendererRef.current) {
        rendererRef.current = (rendererFactory ?? ((el) => new LightweightChartRenderer(el)))(containerRef.current);
      }
      rendererRef.current.setData(items);
    };

    const applyEvent = (event: MarketCandleEvent, isClose: boolean) => {
      const candle = eventToCandle(event);
      if (!candle || cancelled) return;
      if (candle.delayedFlag !== undefined) setDelayedFlag(candle.delayedFlag);
      if (candle.source) setSource(candle.source);
      const result = applyCandleEvent(candlesRef.current, candle, interval, isClose);
      if (result.gap) {
        // Never fabricate intermediate bars across a gap.
        setGap(true);
        setPhase("insufficient_data");
        setReason("insufficient_data_for_gap");
        return;
      }
      candlesRef.current = result.candles;
      setCandles(result.candles);
      render(result.candles);
    };

    const offUpdate = activeHub.onCandleUpdate((e) => applyEvent(e, false));
    const offClose = activeHub.onCandleClose((e) => applyEvent(e, true));
    const offState = activeHub.onConnectionState((state) => { if (!cancelled) setHubState(state); });
    const offStatus = activeHub.onStreamStatus((status) => {
      if (cancelled || !status) return;
      if (status.status === "down") {
        setStreamDown(true);
        setReason(String(status.reason ?? "provider_down"));
      } else {
        setStreamDown(false);
      }
    });

    (async () => {
      try {
        const history = await activeApi.getHistory(symbol, interval, "3mo");
        if (cancelled) return;
        if (history.status !== "ok" || history.candles.length === 0) {
          setDelayedFlag(history.delayed ?? true);
          setSource(history.source);
          setPhase("insufficient_data");
          setReason(history.reason ?? "insufficient_data_for_this_window");
          return;
        }
        candlesRef.current = history.candles;
        setCandles(history.candles);
        setDelayedFlag(history.delayed ?? true);
        setSource(history.source);
        render(history.candles);
        setPhase("ready");

        await activeHub.start();
        if (cancelled) return;
        const result = await activeHub.subscribe(symbol, interval);
        if (cancelled) return;
        if (!result.subscribed) {
          setStreamDown(true);
          setReason("upstream_subscription_failed");
        }
      } catch (err: any) {
        if (cancelled) return;
        const status = err?.status;
        const body = err?.body ?? err?.detail;
        if (status === 400 && (body?.errors || err?.code === "validation_error")) {
          const messages = body?.errors
            ? Object.entries(body.errors as Record<string, unknown>).flatMap(([f, m]) => (Array.isArray(m) ? (m as string[]).map((x) => `${f}: ${x}`) : [`${f}: ${String(m)}`]))
            : [err?.message ?? "Invalid request"];
          setFieldError(messages.join("; ") || err?.message || "Invalid request");
          setPhase("insufficient_data");
          setReason("invalid_request");
          return;
        }
        if (candlesRef.current.length === 0) {
          setPhase("insufficient_data");
          setReason("insufficient_data_for_this_window");
        } else {
          setStreamDown(true);
          setReason("hub_unavailable");
        }
      }
    })();

    return () => {
      cancelled = true;
      offUpdate();
      offClose();
      offState();
      offStatus();
      void activeHub.unsubscribe(symbol, interval).catch(() => undefined);
      rendererRef.current?.destroy();
      rendererRef.current = null;
    };
  }, [symbol, interval, api, hub, rendererFactory]);

  const badge = deriveBadgeState(hubState, delayedFlag, streamDown);
  const session = deriveMarketSession(new Date());
  const last = candles.length > 0 ? candles[candles.length - 1] : null;

  return (
    <section className="market-chart" aria-label={`${symbol} ${interval} candle chart`}>
      <div className="market-chart__toolbar">
        <div className="market-chart__identity">
          <strong>{symbol}</strong>
          <span data-testid="connection-badge" className={`market-badge market-badge--${badge.toLowerCase()}`}>
            {badge}
          </span>
          {source && <span className="market-chart__source">source: {source}</span>}
          <span data-testid="market-status-line" className="market-chart__session">
            {session.status.toUpperCase()} — {session.note}
          </span>
        </div>
        <div className="market-chart__intervals" role="group" aria-label="Timeframe">
          {MARKET_INTERVALS.map((tf) => (
            <button
              key={tf}
              type="button"
              aria-pressed={tf === interval}
              className={tf === interval ? "active" : ""}
              onClick={() => onIntervalChange?.(tf)}
            >
              {tf}
            </button>
          ))}
        </div>
      </div>

      {phase === "connecting" && (
        <div data-testid="connecting-state" className="market-chart__state">connecting…</div>
      )}
      {fieldError && (
        <div data-testid="field-error" className="market-chart__state market-chart__state--error">
          {fieldError}
        </div>
      )}
      {!fieldError && (phase === "insufficient_data" || gap) && (
        <div data-testid="insufficient-data" className="market-chart__state">
          No chart data available{reason ? ` (${reason})` : ""}. {delayedFlag ? "Data is delayed." : ""} No synthetic candles are shown.
        </div>
      )}

      <div ref={containerRef} data-testid="candle-chart-container" className="market-chart__canvas" />

      {last && (
        <div data-testid="ohlc-readout" className="market-chart__ohlc">
          <span>O {last.open}</span>
          <span>H {last.high}</span>
          <span>L {last.low}</span>
          <span>C {last.close}</span>
          <span>V {last.volume}</span>
          <span>{last.isClosed ? "closed" : "open"}</span>
        </div>
      )}
    </section>
  );
}
