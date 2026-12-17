import React from "react";
import { render, screen, fireEvent } from "@testing-library/react";
import { AdvancedRiskPanel } from "../../components/risk/var/AdvancedRiskPanel";
import type { AdvancedRiskResponse } from "../../types/advancedRisk";

const baseResponse: AdvancedRiskResponse = {
  methodology: "m4-quant-v1",
  dataWindowStart: "2024-01-01",
  dataWindowEnd: "2024-01-10",
  source: "yfinance",
  warnings: [],
  errors: [],
  correlationId: "c1",
  requestId: "r1",
  metrics: [
    { name: "volatility_annualized", value: 0.2, method: "sample_std_ddof1_sqrt_time", unit: "fraction", inputsHash: "h", dataWindowStart: "2024-01-01", dataWindowEnd: "2024-01-10", frequency: "daily", confidence: null, currency: "USD", annualization: "daily:252", dataSource: "yfinance", status: "ok", reason: "", assetClass: "", symbol: "" },
  ],
};

describe("M5 AdvancedRiskPanel", () => {
  it("renders unavailable metrics with reason (never zero)", () => {
    const data: AdvancedRiskResponse = {
      ...baseResponse,
      metrics: [
        { name: "bond_duration", value: null, method: "reported_macaulay_duration", unit: "years", inputsHash: "h", dataWindowStart: "2024-01-01", dataWindowEnd: "2024-01-10", frequency: "daily", confidence: null, currency: "USD", annualization: "daily:252", dataSource: "yfinance", status: "unavailable", reason: "BondDetail.duration missing; cannot compute without curve/cashflow inputs", assetClass: "BOND", symbol: "BOND1" },
      ],
    };
    render(<AdvancedRiskPanel data={data} isLoading={false} error={null} onRun={jest.fn()} />);
    expect(screen.getByText(/Not available — BondDetail.duration missing/i)).toBeInTheDocument();
    expect(screen.queryByText(/^0$/)).not.toBeInTheDocument();
  });

  it("shows loading skeletons", () => {
    const { container } = render(<AdvancedRiskPanel data={null} isLoading={true} error={null} onRun={jest.fn()} />);
    expect(container.querySelectorAll(".adv-skeleton").length).toBeGreaterThan(0);
  });

  it("shows error state with retry", () => {
    const onRun = jest.fn();
    render(<AdvancedRiskPanel data={null} isLoading={false} error="API down" onRun={onRun} />);
    expect(screen.getByText(/Could not load advanced metrics/i)).toBeInTheDocument();
    fireEvent.click(screen.getByText("Retry"));
    expect(onRun).toHaveBeenCalled();
  });

  it("renders component VaR bars for N symbols (ranked)", () => {
    const data: AdvancedRiskResponse = {
      ...baseResponse,
      metrics: [
        { name: "marginal_var", value: 0.01, method: "parametric_marginal_var", unit: "fraction", inputsHash: "h", dataWindowStart: "2024-01-01", dataWindowEnd: "2024-01-10", frequency: "daily", confidence: 0.95, currency: "USD", annualization: "daily:252", dataSource: "yfinance", status: "ok", reason: "", assetClass: "", symbol: "AAPL" },
        { name: "component_var", value: 0.02, method: "parametric_component_var", unit: "fraction", inputsHash: "h", dataWindowStart: "2024-01-01", dataWindowEnd: "2024-01-10", frequency: "daily", confidence: 0.95, currency: "USD", annualization: "daily:252", dataSource: "yfinance", status: "ok", reason: "", assetClass: "", symbol: "AAPL" },
        { name: "marginal_var", value: 0.005, method: "parametric_marginal_var", unit: "fraction", inputsHash: "h", dataWindowStart: "2024-01-01", dataWindowEnd: "2024-01-10", frequency: "daily", confidence: 0.95, currency: "USD", annualization: "daily:252", dataSource: "yfinance", status: "ok", reason: "", assetClass: "", symbol: "MSFT" },
        { name: "component_var", value: 0.01, method: "parametric_component_var", unit: "fraction", inputsHash: "h", dataWindowStart: "2024-01-01", dataWindowEnd: "2024-01-10", frequency: "daily", confidence: 0.95, currency: "USD", annualization: "daily:252", dataSource: "yfinance", status: "ok", reason: "", assetClass: "", symbol: "MSFT" },
      ],
    };
    const { container } = render(<AdvancedRiskPanel data={data} isLoading={false} error={null} onRun={jest.fn()} />);
    expect(container.querySelectorAll(".adv-bar-row").length).toBe(2);
    expect(screen.getByText("AAPL")).toBeInTheDocument();
    expect(screen.getByText("MSFT")).toBeInTheDocument();
  });

  it("shows data-source badge and methodology metadata", () => {
    render(<AdvancedRiskPanel data={baseResponse} isLoading={false} error={null} onRun={jest.fn()} />);
    expect(screen.getByText(/yfinance \(beta\)/i)).toBeInTheDocument();
    expect(screen.getByText(/Methodology: m4-quant-v1/i)).toBeInTheDocument();
  });

  it("renders correlation heatmap NxN from pairwise engine output", () => {
    const mk = (a: string, b: string, v: number) => ({
      name: "correlation_pair", value: v, method: "pearson_pairwise", unit: "ratio", inputsHash: "h",
      dataWindowStart: "2024-01-01", dataWindowEnd: "2024-01-10", frequency: "daily", confidence: null,
      currency: "USD", annualization: "daily:252", dataSource: "yfinance", status: "ok", reason: "",
      assetClass: "", symbol: `${a}|${b}`,
    });
    const data: AdvancedRiskResponse = {
      ...baseResponse,
      metrics: [
        { ...baseResponse.metrics[0], name: "correlation_matrix", value: 0.5, method: "pearson", unit: "matrix_mean" },
        mk("AAPL","AAPL",1), mk("AAPL","MSFT",0.8), mk("AAPL","SPY",0.6),
        mk("MSFT","AAPL",0.8), mk("MSFT","MSFT",1), mk("MSFT","SPY",0.7),
        mk("SPY","AAPL",0.6), mk("SPY","MSFT",0.7), mk("SPY","SPY",1),
      ],
    };
    const { container } = render(<AdvancedRiskPanel data={data} isLoading={false} error={null} onRun={jest.fn()} />);
    expect(screen.getByText(/Correlation matrix \(3x3\)/i)).toBeInTheDocument();
    // 3x3 cells + 3 column headers + 3 row headers = 9 cells
    expect(container.querySelectorAll('.adv-heatmap__cell').length).toBe(9);
    expect(screen.getAllByText('AAPL').length).toBeGreaterThan(0);
  });
});
