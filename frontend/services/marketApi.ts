// Phase 4 live market terminal API + SignalR hub client.
// All market data is proxied through the authenticated ASP.NET API; no browser-side
// provider keys and no fabricated prices.

import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import { apiClient, ApiClientError, getApiOrigin } from "./apiClient";
import { authApi } from "./authApi";

export const MARKET_INTERVALS = ["1m", "5m", "15m", "30m", "1h", "4h", "1d", "1w"] as const;
export type MarketInterval = (typeof MARKET_INTERVALS)[number];

export const INTERVAL_MS: Record<MarketInterval, number> = {
  "1m": 60_000,
  "5m": 5 * 60_000,
  "15m": 15 * 60_000,
  "30m": 30 * 60_000,
  "1h": 60 * 60_000,
  "4h": 4 * 60 * 60_000,
  "1d": 24 * 60 * 60_000,
  "1w": 7 * 24 * 60 * 60_000,
};

export interface MarketCandle {
  time: number; // UTC epoch seconds (lightweight-charts UTCTimestamp)
  open: number;
  high: number;
  low: number;
  close: number;
  volume: number;
  source?: string;
  delayedFlag?: boolean;
  isClosed?: boolean;
}

export interface MarketCandleEvent {
  type?: "candle_update" | "candle_close";
  channel?: string;
  candle: {
    t?: string;
    bucketStartMs?: number;
    o?: number;
    h?: number;
    l?: number;
    c?: number;
    v?: number;
    open?: number;
    high?: number;
    low?: number;
    close?: number;
    volume?: number;
    source?: string;
    delayedFlag?: boolean;
    delayed_flag?: boolean;
    isClosed?: boolean;
  };
}

export interface MarketQuote {
  symbol: string;
  price?: number;
  changePercent?: number;
  change?: number;
  source?: string;
  delayed?: boolean;
  delayedFlag?: boolean;
  status?: string;
}

export interface MarketSymbolResult {
  symbol: string;
  name?: string;
  exchange?: string;
}

export interface MarketApiClient {
  getHistory(symbol: string, interval: MarketInterval, range: string): Promise<{ status: string; candles: MarketCandle[]; source?: string; delayed?: boolean; reason?: string }>;
  getQuote(symbol: string): Promise<MarketQuote>;
  searchSymbols(query: string): Promise<MarketSymbolResult[]>;
}

/** Returns API origin (no /api/v1). Market endpoints are version-neutral /api/market. */
export function marketOrigin(): string {
  const explicit = process.env.NEXT_PUBLIC_MARKET_API_URL;
  if (explicit) {
    try {
      return new URL(explicit).origin;
    } catch {
      // fall through to configured API origin
    }
  }
  return getApiOrigin();
}

function toCanonicalCandle(item: any): MarketCandle | null {
  if (!item || typeof item !== "object") return null;
  const t = item.t;
  const time = typeof item.bucketStartMs === "number"
    ? Math.floor(item.bucketStartMs / 1000)
    : typeof t === "string"
      ? Math.floor(Date.parse(t) / 1000)
      : typeof item.time === "number" ? item.time : NaN;
  const open = Number(item.o ?? item.open);
  const high = Number(item.h ?? item.high);
  const low = Number(item.l ?? item.low);
  const close = Number(item.c ?? item.close);
  const volume = Number(item.v ?? item.volume ?? 0);
  if (!Number.isFinite(time) || !Number.isFinite(open) || !Number.isFinite(high)
    || !Number.isFinite(low) || !Number.isFinite(close)) return null;
  return {
    time,
    open,
    high,
    low,
    close,
    volume: Number.isFinite(volume) ? volume : 0,
    source: item.source,
    delayedFlag: Boolean(item.delayedFlag ?? item.delayed_flag ?? false),
    isClosed: item.isClosed !== false,
  };
}

export const marketApi: MarketApiClient = {
  async getHistory(symbol, interval, range) {
    const url = `${marketOrigin()}/api/market/history/${encodeURIComponent(symbol)}`;
    try {
      const data = await apiClient.get<any>(url, { interval, range });
      const candles = Array.isArray(data?.candles)
        ? data.candles.map(toCanonicalCandle).filter((c: MarketCandle | null): c is MarketCandle => c !== null)
        : [];
      return {
        status: data?.status ?? "unavailable",
        candles,
        source: data?.source,
        delayed: Boolean(data?.delayed ?? true),
        reason: data?.reason,
      };
    } catch (err: any) {
      const body = err?.body ?? err?.detail;
      if (process.env.NODE_ENV !== "production" && err?.status === 422) {
        console.debug("[marketApi.getHistory] 422 body", body);
      }
      if (err?.status === 422 && body?.status === "insufficient_data") {
        return {
          status: "insufficient_data",
          candles: [],
          source: body?.source,
          delayed: Boolean(body?.delayed ?? true),
          reason: body?.reason ?? body?.quality?.reason ?? "insufficient_data",
        };
      }
      // 400 ProblemDetails (field validation) - surface field message
      if (err?.status === 400 && body?.errors && typeof body.errors === "object") {
        const messages = Object.entries(body.errors as Record<string, string[]>)
          .flatMap(([field, msgs]) => (Array.isArray(msgs) ? msgs.map((m) => `${field}: ${m}`) : []));
        throw new ApiClientError({
          status: 400,
          message: messages[0] ?? (body?.title || "Invalid market history request."),
          code: "validation_error",
          detail: body.errors,
          body,
        });
      }
      throw err;
    }
  },

  async getQuote(symbol) {
    const url = `${marketOrigin()}/api/market/quote/${encodeURIComponent(symbol)}`;
    const data: any = await apiClient.get(url);
    return {
      symbol: data?.symbol ?? symbol,
      price: typeof data?.price === "number" ? data.price : Number(data?.c ?? data?.close),
      changePercent: typeof data?.changePercent === "number"
        ? data.changePercent
        : typeof data?.dp === "number" ? data.dp : undefined,
      change: typeof data?.change === "number" ? data.change : undefined,
      source: data?.source ?? data?.provider,
      delayed: data?.delayed !== false,
      delayedFlag: Boolean(data?.delayedFlag ?? data?.delayed_flag ?? data?.delayed ?? true),
      status: data?.status,
    };
  },

  async searchSymbols(query) {
    const url = `${marketOrigin()}/api/market/symbols`;
    const data: any = await apiClient.get(url, { q: query });
    const results = Array.isArray(data?.results) ? data.results : [];
    return results
      .map((item: any) => typeof item === "string" ? { symbol: item } : { symbol: item?.symbol, name: item?.name, exchange: item?.exchange })
      .filter((item: MarketSymbolResult) => Boolean(item.symbol));
  },
};

export type HubConnectionStateName = "connecting" | "connected" | "reconnecting" | "disconnected";

export interface IMarketHubClient {
  start(): Promise<void>;
  stop(): Promise<void>;
  subscribe(symbol: string, interval: MarketInterval): Promise<{ subscribed: boolean; delayed?: boolean }>;
  unsubscribe(symbol: string, interval: MarketInterval): Promise<void>;
  onConnectionState(cb: (state: HubConnectionStateName) => void): () => void;
  onCandleUpdate(cb: (event: MarketCandleEvent) => void): () => void;
  onCandleClose(cb: (event: MarketCandleEvent) => void): () => void;
  onTick(cb: (tick: any) => void): () => void;
  onStreamStatus(cb: (status: any) => void): () => void;
}

export function marketHubUrl(): string {
  const configured = process.env.NEXT_PUBLIC_MARKET_HUB_URL;
  if (configured) return configured;
  return `${marketOrigin()}/hubs/market`;
}

export class SignalRMarketHub implements IMarketHubClient {
  private connection: HubConnection | null = null;

  private ensureConnection(): HubConnection {
    if (this.connection) return this.connection;
    const conn = new HubConnectionBuilder()
      .withUrl(marketHubUrl(), { accessTokenFactory: () => authApi.getToken() ?? "" })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();
    conn.onreconnecting(() => this.emitState("reconnecting"));
    conn.onreconnected(() => this.emitState("connected"));
    conn.onclose(() => this.emitState("disconnected"));
    this.connection = conn;
    return conn;
  }

  private stateListeners = new Set<(state: HubConnectionStateName) => void>();
  private emitState(state: HubConnectionStateName): void {
    this.stateListeners.forEach((cb) => cb(state));
  }

  private emitStateFromConnection(): void {
    const state = this.connection?.state;
    if (state === HubConnectionState.Connected) this.emitState("connected");
    else if (state === HubConnectionState.Reconnecting) this.emitState("reconnecting");
    else if (state === HubConnectionState.Disconnected) this.emitState("disconnected");
    else this.emitState("connecting");
  }

  async start(): Promise<void> {
    this.emitState("connecting");
    const conn = this.ensureConnection();
    if (conn.state === HubConnectionState.Disconnected) {
      await conn.start();
    }
    this.emitStateFromConnection();
  }

  async stop(): Promise<void> {
    if (!this.connection) return;
    await this.connection.stop();
    this.emitState("disconnected");
  }

  async subscribe(symbol: string, interval: MarketInterval): Promise<{ subscribed: boolean; delayed?: boolean }> {
    return await this.ensureConnection().invoke("Subscribe", symbol, interval);
  }

  async unsubscribe(symbol: string, interval: MarketInterval): Promise<void> {
    if (this.connection?.state === HubConnectionState.Connected) {
      await this.connection.invoke("Unsubscribe", symbol, interval);
    }
  }

  onConnectionState(cb: (state: HubConnectionStateName) => void): () => void {
    this.stateListeners.add(cb);
    return () => { this.stateListeners.delete(cb); };
  }

  onCandleUpdate(cb: (event: MarketCandleEvent) => void): () => void {
    const conn = this.ensureConnection();
    conn.on("candleUpdate", cb);
    return () => { conn.off("candleUpdate", cb); };
  }

  onCandleClose(cb: (event: MarketCandleEvent) => void): () => void {
    const conn = this.ensureConnection();
    conn.on("candleClose", cb);
    return () => { conn.off("candleClose", cb); };
  }

  onTick(cb: (tick: any) => void): () => void {
    const conn = this.ensureConnection();
    conn.on("tick", cb);
    return () => { conn.off("tick", cb); };
  }

  onStreamStatus(cb: (status: any) => void): () => void {
    const conn = this.ensureConnection();
    conn.on("streamStatus", cb);
    return () => { conn.off("streamStatus", cb); };
  }
}
