import React from "react";
import { render, screen, fireEvent, waitFor, act } from "@testing-library/react";
import WatchlistPanel from "../../components/charts/WatchlistPanel";
import { MarketApiClient, MarketQuote, MarketSymbolResult } from "../../services/marketApi";
import { TOKEN_STORAGE_KEY } from "../../services/authApi";

class MockHub {
  private stateCbs = new Set<(s: any) => void>();
  private tickCbs = new Set<(t: any) => void>();
  onConnectionState(cb: any) { this.stateCbs.add(cb); return () => { this.stateCbs.delete(cb); }; }
  onTick(cb: any) { this.tickCbs.add(cb); return () => { this.tickCbs.delete(cb); }; }
  emitState(s: any) { act(() => { this.stateCbs.forEach((cb) => cb(s)); }); }
  emitTick(t: any) { act(() => { this.tickCbs.forEach((cb) => cb(t)); }); }
}

class MockApi implements MarketApiClient {
  quotes: Record<string, { price: number; changePercent: number }>;
  constructor() {
    this.quotes = { AAPL: { price: 190, changePercent: 1.25 }, MSFT: { price: 400, changePercent: -0.5 } };
  }
  getHistory = jest.fn(async () => ({ status: "ok", candles: [] }));
  getQuote = jest.fn(async (symbol: string): Promise<MarketQuote> => ({
    symbol,
    price: this.quotes[symbol]?.price,
    changePercent: this.quotes[symbol]?.changePercent,
    source: "finnhub",
    delayedFlag: true,
    status: "ok",
  }));
  searchSymbols = jest.fn(async (): Promise<MarketSymbolResult[]> => [{ symbol: "NVDA", name: "NVIDIA" }]);
  addQuote(symbol: string, price: number) { this.quotes[symbol] = { price, changePercent: 2 }; }
}

beforeEach(() => {
  localStorage.clear();
  jest.clearAllMocks();
});

describe("WatchlistPanel", () => {
  it("loads quotes + % change, persists per-user watchlist, and applies hub tick updates", async () => {
    // JWT with sub=user-42 (unsigned base64 payload is fine for client-side key derivation)
    const token = `hdr.${btoa(JSON.stringify({ sub: "user-42" }))}.sig`;
    localStorage.setItem(TOKEN_STORAGE_KEY, token);
    const api = new MockApi();
    const hub = new MockHub();
    const onSelect = jest.fn();

    render(<WatchlistPanel api={api} hub={hub as any} onSelectSymbol={onSelect} />);

    await waitFor(() => expect(screen.getByTestId("quote-AAPL")).toHaveTextContent("190.00"));
    expect(screen.getByTestId("quote-AAPL")).toHaveTextContent("+1.25%");
    hub.emitState("connected");
    expect(screen.getByTestId("watchlist-badge")).toHaveTextContent("Delayed");
    expect(screen.getByTestId("watchlist-market-status")).toHaveTextContent(/OPEN|CLOSED/);
    expect(localStorage.getItem("risklens_watchlist:user-42")).toContain("AAPL");

    fireEvent.change(screen.getByLabelText("Symbol search"), { target: { value: "NV" } });
    fireEvent.click(screen.getByRole("button", { name: "Search" }));
    await waitFor(() => expect(screen.getByTestId("symbol-search-results")).toHaveTextContent("NVDA"));
    fireEvent.click(screen.getByRole("button", { name: /NVDA/ }));
    expect(onSelect).toHaveBeenCalledWith("NVDA");
    await waitFor(() => expect(localStorage.getItem("risklens_watchlist:user-42")).toContain("NVDA"));

    hub.emitTick({ symbol: "AAPL", price: 195.5, source: "finnhub", delayed_flag: true });
    expect(screen.getByTestId("quote-AAPL")).toHaveTextContent("195.50");
  });
});
