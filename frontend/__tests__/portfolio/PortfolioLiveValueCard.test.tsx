import React from "react";
import { render, screen, waitFor } from "@testing-library/react";
import PortfolioLiveValueCard from "../../components/portfolio/PortfolioLiveValueCard";

jest.mock("@microsoft/signalr", () => {
  class FakeConnection {
    private handlers: Record<string, Function[]> = {};
    on(name: string, cb: Function) { (this.handlers[name] ??= []).push(cb); return this; }
    onreconnecting() { return this; }
    onreconnected() { return this; }
    onclose() { return this; }
    start = jest.fn(async () => undefined);
    stop = jest.fn(async () => undefined);
    invoke = jest.fn(async () => undefined);
  }
  const builder: any = {};
  builder.withUrl = jest.fn(() => builder);
  builder.withAutomaticReconnect = jest.fn(() => builder);
  builder.configureLogging = jest.fn(() => builder);
  builder.build = jest.fn(() => new FakeConnection());
  return {
    HubConnectionBuilder: jest.fn(() => builder),
    HubConnectionState: { Connected: "Connected" },
    LogLevel: { Warning: "Warning" },
  };
});

const mockGet: any = jest.fn();
const mockPost: any = jest.fn(async () => ({ riskAsOfUtc: "2026-12-30T12:05:00Z" }));
jest.mock("../../services/apiClient", () => ({
  apiClient: {
    getBaseURL: () => "http://localhost:8000/api/v1",
    get: (...args: any[]) => mockGet(...args),
    post: (...args: any[]) => mockPost(...args),
  },
}));

jest.mock("../../services/authApi", () => ({
  authApi: { getToken: () => "token" },
}));

describe("PortfolioLiveValueCard", () => {
  beforeEach(() => {
    mockGet.mockReset();
    mockPost.mockClear();
  });

  it("shows delayed valuation and stale risk-as-of clock distinctly", async () => {
    mockGet.mockResolvedValue({
      portfolioId: "p1",
      valuation: { marketValue: 1500, unrealizedPnl: 250, asOfUtc: "2026-12-30T12:00:00Z", delayed: true, freshness: "delayed", priceSource: "finnhub" },
      risk: { asOfUtc: "2026-12-30T11:00:00Z", isStale: true, freshnessLabel: "stale", source: "market_data_service" },
    });
    render(<PortfolioLiveValueCard portfolioId="p1" />);

    await waitFor(() => expect(screen.getByTestId("live-market-value")).toHaveTextContent("1,500.00"));
    expect(screen.getByTestId("valuation-freshness-badge")).toHaveTextContent("Delayed");
    expect(screen.getByTestId("valuation-asof")).toHaveTextContent("prices as of");
    expect(screen.getByTestId("risk-asof")).toHaveTextContent("risk as of");
    expect(screen.getByTestId("risk-asof")).toHaveTextContent("stale");
  });

  it("shows no-price state (never Live) when holdings have no resolved price", async () => {
    mockGet.mockResolvedValue({
      portfolioId: "p1",
      valuation: { marketValue: null, unrealizedPnl: null, asOfUtc: null, delayed: false, freshness: "unknown", priceSource: null },
      risk: { asOfUtc: null, isStale: false, freshnessLabel: "risk_not_computed", source: null },
    });
    render(<PortfolioLiveValueCard portfolioId="p1" />);

    await waitFor(() => expect(screen.getByTestId("valuation-freshness-badge")).toHaveTextContent("No price"));
    expect(screen.getByTestId("live-market-value")).toHaveTextContent("—");
    expect(screen.getByTestId("live-pnl")).toHaveTextContent("P&L —");
    expect(screen.getByTestId("valuation-asof")).toHaveTextContent("no price yet");
    expect(screen.getByTestId("valuation-freshness-badge")).not.toHaveTextContent("Live");
  });

  it("shows USDT quote note for crypto-priced valuation", async () => {
    mockGet.mockResolvedValue({
      portfolioId: "p1",
      valuation: { marketValue: 25000, unrealizedPnl: 5000, asOfUtc: "2026-12-30T12:00:00Z", delayed: false, freshness: "live", priceSource: "binance", quoteAsset: "USDT", quoteNote: "USDT is a stablecoin quote asset, not USD" },
      risk: { asOfUtc: null, isStale: false, freshnessLabel: "risk_not_computed", source: null },
    });
    render(<PortfolioLiveValueCard portfolioId="p1" />);

    await waitFor(() => expect(screen.getByTestId("live-market-value")).toHaveTextContent("25,000.00"));
    expect(screen.getByTestId("valuation-freshness-badge")).toHaveTextContent("Live");
    expect(screen.getByTestId("valuation-quote-asset")).toHaveTextContent("priced in USDT");
    expect(screen.getByTestId("valuation-quote-asset")).toHaveTextContent("not USD");
  });
});
