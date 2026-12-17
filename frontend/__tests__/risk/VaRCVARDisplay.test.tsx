import React from "react";
import { render, screen } from "@testing-library/react";
import { VarResultsPanel } from "../../components/risk/var/VarResultsPanel";

const metrics = {
  sharpeRatio: 1.5,
  sortinoRatio: 2.0,
  maxDrawdown: -0.12,
  annualizedVolatility: 0.18,
  annualizedReturn: 0.11,
  correlationMatrix: [[1, 0.5], [0.5, 1]],
  tickers: ["AAPL", "MSFT"],
};

describe("VarResultsPanel (current metric shapes)", () => {
  it("renders VaR and CVaR values", () => {
    const { container } = render(<VarResultsPanel riskLoading={false} riskError={null} varData={{ varDollar: 3200, varPct: 0.0256, method: "historical", confidenceLevel: 0.95, timeHorizon: 1 }} cvarData={{ cvarDollar: 4500, cvarPct: 0.036 }} metrics={metrics} confidence={0.95} />);
    expect(container.textContent).toMatch(/VaR/);
    expect(container.textContent).toMatch(/CVaR/);
    // values rendered by fmtCurrency (locale-formatted)
    expect(container.textContent).toMatch(/\$3\.2K|3,200|3200/);
  });

  it("shows loading state", () => {
    render(<VarResultsPanel riskLoading={true} riskError={null} varData={null} cvarData={null} metrics={{}} confidence={0.95} />);
    expect(screen.getByText(/Calculating risk metrics/i)).toBeInTheDocument();
  });

  it("shows error state", () => {
    render(<VarResultsPanel riskLoading={false} riskError="boom" varData={null} cvarData={null} metrics={{}} confidence={0.95} />);
    expect(screen.getByText("boom")).toBeInTheDocument();
  });

  it("shows empty state when no data", () => {
    render(<VarResultsPanel riskLoading={false} riskError={null} varData={null} cvarData={null} metrics={{}} confidence={0.95} />);
    expect(screen.getByText(/No risk data available/i)).toBeInTheDocument();
  });
});
