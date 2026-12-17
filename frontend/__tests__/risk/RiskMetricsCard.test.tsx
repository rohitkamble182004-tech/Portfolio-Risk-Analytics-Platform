import React from "react";
import { render, screen } from "@testing-library/react";
import { RiskMetricCard } from "../../components/risk/var/RiskMetricCard";

describe("RiskMetricCard (current shape)", () => {
  it("renders label and value", () => {
    render(<RiskMetricCard label="Sharpe Ratio" value="1.800" sub="Risk-adjusted return" color="var(--cyan)" />);
    expect(screen.getByText("Sharpe Ratio")).toBeInTheDocument();
    expect(screen.getByText("1.800")).toBeInTheDocument();
    expect(screen.getByText("Risk-adjusted return")).toBeInTheDocument();
  });

  it("renders fallback dash when value empty", () => {
    render(<RiskMetricCard label="Beta" value="" />);
    expect(screen.getByText("—")).toBeInTheDocument();
  });
});
