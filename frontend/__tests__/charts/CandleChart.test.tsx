import React from "react";
import { render, screen, fireEvent, waitFor, act } from "@testing-library/react";
import CandleChart from "../../components/charts/CandleChart";
import { ICandleChartRenderer } from "../../components/charts/lightweightChartRenderer";
import {
  IMarketHubClient,
  MarketApiClient,
  MarketCandle,
  MarketCandleEvent,
  MarketInterval,
  MarketQuote,
  MarketSymbolResult,
} from "../../services/marketApi";

class MockHub implements IMarketHubClient {
  private stateCbs = new Set<(s: any) => void>();
  private updateCbs = new Set<(e: MarketCandleEvent) => void>();
  private closeCbs = new Set<(e: MarketCandleEvent) => void>();
  private tickCbs = new Set<(t: any) => void>();
  private statusCbs = new Set<(s: any) => void>();
  start = jest.fn(async () => { this.emitState("connected"); });
  stop = jest.fn(async () => undefined);
  subscribe = jest.fn(async () => ({ subscribed: true, delayed: true }));
  unsubscribe = jest.fn(async () => undefined);
  onConnectionState(cb: any) { this.stateCbs.add(cb); return () => { this.stateCbs.delete(cb); }; }
  onCandleUpdate(cb: any) { this.updateCbs.add(cb); return () => { this.updateCbs.delete(cb); }; }
  onCandleClose(cb: any) { this.closeCbs.add(cb); return () => { this.closeCbs.delete(cb); }; }
  onTick(cb: any) { this.tickCbs.add(cb); return () => { this.tickCbs.delete(cb); }; }
  onStreamStatus(cb: any) { this.statusCbs.add(cb); return () => { this.statusCbs.delete(cb); }; }
  emitState(s: any) { act(() => { this.stateCbs.forEach((cb) => cb(s)); }); }
  emitUpdate(e: MarketCandleEvent) { act(() => { this.updateCbs.forEach((cb) => cb(e)); }); }
  emitClose(e: MarketCandleEvent) { act(() => { this.closeCbs.forEach((cb) => cb(e)); }); }
  emitTick(t: any) { act(() => { this.tickCbs.forEach((cb) => cb(t)); }); }
  emitStatus(s: any) { act(() => { this.statusCbs.forEach((cb) => cb(s)); }); }
}

class MockRenderer implements ICandleChartRenderer {
  static instances: MockRenderer[] = [];
  data: MarketCandle[] = [];
  destroyed = false;
  constructor() { MockRenderer.instances.push(this); }
  setData(candles: MarketCandle[]) { this.data = candles; }
  destroy() { this.destroyed = true; }
}

class MockApi implements MarketApiClient {
  constructor(private response: { status: string; candles: MarketCandle[]; source?: string; delayed?: boolean; reason?: string }) {}
  getHistory = jest.fn(async () => this.response);
  getQuote = jest.fn(async (): Promise<MarketQuote> => ({ symbol: "AAPL", status: "ok" }));
  searchSymbols = jest.fn(async (): Promise<MarketSymbolResult[]> => []);
}

const bar = (minute: number, close: number, delayedFlag = false) => ({
  time: Date.UTC(2026, 0, 1, 0, minute) / 1000,
  open: close - 1,
  high: close + 1,
  low: close - 2,
  close,
  volume: 10,
  source: "finnhub",
  delayedFlag,
  isClosed: true,
});

const event = (minute: number, close: number, extra: Record<string, any> = {}): MarketCandleEvent => ({
  type: "candle_update",
  candle: {
    t: new Date(Date.UTC(2026, 0, 1, 0, minute)).toISOString().replace(".000Z", "Z"),
    o: close - 1,
    h: close + 1,
    l: close - 2,
    c: close,
    v: 5,
    source: "finnhub",
    delayedFlag: false,
    ...extra,
  },
});

beforeEach(() => {
  MockRenderer.instances = [];
  jest.clearAllMocks();
});

describe("CandleChart", () => {
  it("renders history then applies an update event; close event finalizes the last bar", async () => {
    const hub = new MockHub();
    const api = new MockApi({ status: "ok", candles: [bar(1, 101), bar(2, 102)], source: "finnhub", delayed: false });
    const onIntervalChange = jest.fn();

    render(<CandleChart symbol="AAPL" interval="1m" hub={hub} api={api} rendererFactory={() => new MockRenderer()} onIntervalChange={onIntervalChange} />);

    await waitFor(() => expect(api.getHistory).toHaveBeenCalledWith("AAPL", "1m", "3mo"));
    await waitFor(() => expect(hub.subscribe).toHaveBeenCalledWith("AAPL", "1m"));
    expect(MockRenderer.instances[0].data).toHaveLength(2);
    expect(screen.getByTestId("connection-badge")).toHaveTextContent("Live");

    hub.emitUpdate(event(3, 103));
    expect(MockRenderer.instances[0].data).toHaveLength(3);
    expect(screen.getByTestId("ohlc-readout")).toHaveTextContent("C 103");
    expect(screen.getByTestId("ohlc-readout")).toHaveTextContent("open");

    hub.emitUpdate(event(3, 104, { h: 105, v: 7 }));
    expect(MockRenderer.instances[0].data).toHaveLength(3);
    expect(screen.getByTestId("ohlc-readout")).toHaveTextContent("C 104");

    hub.emitClose({ ...event(3, 104), type: "candle_close", candle: { ...event(3, 104).candle, isClosed: true } });
    expect(screen.getByTestId("ohlc-readout")).toHaveTextContent("closed");

    fireEvent.click(screen.getByRole("button", { name: "5m" }));
    expect(onIntervalChange).toHaveBeenCalledWith("5m");
  });

  it("shows Delayed badge (never Live) for delayed feeds", async () => {
    const hub = new MockHub();
    const api = new MockApi({ status: "ok", candles: [bar(1, 101, true)], source: "finnhub", delayed: true });

    render(<CandleChart symbol="AAPL" interval="1m" hub={hub} api={api} rendererFactory={() => new MockRenderer()} />);

    await waitFor(() => expect(screen.getByTestId("connection-badge")).toHaveTextContent("Delayed"));
    expect(screen.queryByText("Live")).toBeNull();
  });

  it("shows Reconnecting state on hub reconnect", async () => {
    const hub = new MockHub();
    const api = new MockApi({ status: "ok", candles: [bar(1, 101)], delayed: false });

    render(<CandleChart symbol="AAPL" interval="1m" hub={hub} api={api} rendererFactory={() => new MockRenderer()} />);
    await waitFor(() => expect(screen.getByTestId("connection-badge")).toHaveTextContent("Live"));

    hub.emitState("reconnecting");
    expect(screen.getByTestId("connection-badge")).toHaveTextContent("Reconnecting");
  });

  it("shows insufficient-data empty state (not error) for 422 insufficient_data with delayed label", async () => {
    const hub = new MockHub();
    const api = new MockApi({ status: "insufficient_data", candles: [], reason: "insufficient_bars:0<20", delayed: true });

    render(<CandleChart symbol="AAPL" interval="1m" hub={hub} api={api} rendererFactory={() => new MockRenderer()} />);

    await waitFor(() => expect(screen.getByTestId("insufficient-data")).toHaveTextContent("No chart data available"));
    expect(screen.getByTestId("insufficient-data")).toHaveTextContent("insufficient_bars:0<20");
    expect(screen.getByTestId("insufficient-data")).toHaveTextContent("Data is delayed");
    expect(screen.queryByTestId("field-error")).toBeNull();
    // delayed label is visible; badge must never claim Live
    expect(screen.getByTestId("connection-badge")).not.toHaveTextContent("Live");
    expect(MockRenderer.instances).toHaveLength(0);
    expect(screen.queryByTestId("ohlc-readout")).toBeNull();
    expect(hub.subscribe).not.toHaveBeenCalled();
  });

  it("renders inline field error for 400 ProblemDetails (not generic no-data)", async () => {
    const hub = new MockHub();
    const api: MarketApiClient = {
      getHistory: jest.fn(async () => {
        const err: any = new Error("Interval 'banana' is not supported.");
        err.status = 400;
        err.code = "validation_error";
        err.body = { title: "Invalid market history request.", status: 400, errors: { interval: ["Interval 'banana' is not supported."] } };
        throw err;
      }),
      getQuote: jest.fn(async (): Promise<MarketQuote> => ({ symbol: "AAPL", status: "ok" })),
      searchSymbols: jest.fn(async (): Promise<MarketSymbolResult[]> => []),
    };

    render(<CandleChart symbol="AAPL" interval="1m" hub={hub} api={api} rendererFactory={() => new MockRenderer()} />);

    await waitFor(() => expect(screen.getByTestId("field-error")).toHaveTextContent("interval: Interval 'banana' is not supported."));
    expect(screen.queryByTestId("insufficient-data")).toBeNull();
  });

  it("surfaces a gap without inserting fabricated bars", async () => {
    const hub = new MockHub();
    const api = new MockApi({ status: "ok", candles: [bar(1, 101), bar(2, 102)], delayed: true });

    render(<CandleChart symbol="AAPL" interval="1m" hub={hub} api={api} rendererFactory={() => new MockRenderer()} />);
    await waitFor(() => expect(hub.subscribe).toHaveBeenCalled());
    const countBefore = MockRenderer.instances[0].data.length;

    // Jump 2 buckets ahead (00:05 after 00:02) -> gap, no synthetic bars.
    hub.emitUpdate(event(5, 105));

    expect(screen.getByTestId("insufficient-data")).toHaveTextContent("No chart data available");
    expect(MockRenderer.instances[0].data).toHaveLength(countBefore);
  });
});
