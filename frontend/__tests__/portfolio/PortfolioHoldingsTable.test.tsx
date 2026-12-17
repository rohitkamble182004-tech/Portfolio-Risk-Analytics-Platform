import React from "react";
import { render, screen, fireEvent } from "@testing-library/react";
import { HoldingsTable } from "../../components/portfolio/Table/HoldingsTable";

const mockHoldings: any[] = [
  { id: "h1", ticker: "AAPL", name: "Apple Inc.", quantity: 100, avgCost: 150, currentPrice: 180, marketValue: 18000, weight: 0.45, gainLoss: 3000, gainLossPct: 20, assetClass: "equity", currency: "USD" },
  { id: "h2", ticker: "MSFT", name: "Microsoft Corp.", quantity: 50, avgCost: 300, currentPrice: 280, marketValue: 14000, weight: 0.35, gainLoss: -1000, gainLossPct: -6.67, assetClass: "equity", currency: "USD" },
  { id: "h3", ticker: "GLD", name: "SPDR Gold Shares", quantity: 30, avgCost: 180, currentPrice: 195, marketValue: 5850, weight: 0.20, gainLoss: 450, gainLossPct: 8.33, assetClass: "commodity", currency: "USD" },
];

describe("HoldingsTable", () => {
  it("renders all holdings", () => {
    render(<HoldingsTable holdings={mockHoldings} onRemove={jest.fn()} />);
    expect(screen.getByText("AAPL")).toBeInTheDocument();
    expect(screen.getByText("MSFT")).toBeInTheDocument();
    expect(screen.getByText("GLD")).toBeInTheDocument();
  });

  it("shows original currency and base market value", () => {
    render(<HoldingsTable holdings={mockHoldings} onRemove={jest.fn()} />);
    expect(screen.getAllByText(/USD/).length).toBeGreaterThan(0);
    expect(screen.getByText("Mkt Value (base)")).toBeInTheDocument();
  });

  it("calls onRemove when remove button clicked", () => {
    const onRemove = jest.fn();
    render(<HoldingsTable holdings={mockHoldings} onRemove={onRemove} />);
    const removeButtons = screen.getAllByText("✕");
    fireEvent.click(removeButtons[0]);
    expect(onRemove).toHaveBeenCalledWith("h1");
  });

  it("renders gain/loss values", () => {
    render(<HoldingsTable holdings={mockHoldings} onRemove={jest.fn()} />);
    expect(screen.getByText(/\+.*3,000/)).toBeInTheDocument();
  });
});
