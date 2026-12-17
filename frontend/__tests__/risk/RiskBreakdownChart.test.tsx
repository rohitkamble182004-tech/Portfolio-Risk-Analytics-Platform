import React from "react";
import { render, screen } from "@testing-library/react";
import { AdvancedRiskPanel } from "../../components/risk/var/AdvancedRiskPanel";
import type { AdvancedRiskResponse } from "../../types/advancedRisk";

describe("Risk contribution (current component: AdvancedRiskPanel bars)", () => {
  it("renders component VaR bars from M4 metric shape", () => {
    const data: AdvancedRiskResponse = {
      methodology: "m4-quant-v1", dataWindowStart: "2024-01-01", dataWindowEnd: "2024-01-10", source: "yfinance", warnings: [], errors: [], correlationId: "c", requestId: "r",
      metrics: [
        { name: "component_var", value: 0.02, method: "parametric_component_var", unit: "fraction", inputsHash: "h", dataWindowStart: "2024-01-01", dataWindowEnd: "2024-01-10", frequency: "daily", confidence: 0.95, currency: "USD", annualization: "daily:252", dataSource: "yfinance", status: "ok", reason: "", assetClass: "", symbol: "AAPL" },
        { name: "component_var", value: 0.01, method: "parametric_component_var", unit: "fraction", inputsHash: "h", dataWindowStart: "2024-01-01", dataWindowEnd: "2024-01-10", frequency: "daily", confidence: 0.95, currency: "USD", annualization: "daily:252", dataSource: "yfinance", status: "ok", reason: "", assetClass: "", symbol: "MSFT" },
      ],
    };
    const { container } = render(<AdvancedRiskPanel data={data} isLoading={false} error={null} onRun={jest.fn()} />);
    expect(screen.getByText(/Risk contribution/i)).toBeInTheDocument();
    expect(container.querySelectorAll('.adv-bar-row').length).toBe(2);
  });
});
