import React from "react";
import { render, screen, fireEvent } from "@testing-library/react";
import { AddHoldingForm } from "../../components/portfolio/PortfolioForm";

describe("AddHoldingForm validation", () => {
  it("shows validation errors for empty required fields", async () => {
    render(<AddHoldingForm onSubmit={jest.fn()} />);
    fireEvent.click(screen.getByRole("button", { name: "Add Holding" }));
    expect(await screen.findByText("Ticker is required")).toBeInTheDocument();
    expect(await screen.findByText("Quantity must be > 0")).toBeInTheDocument();
    expect(await screen.findByText("Average cost must be > 0")).toBeInTheDocument();
  });
});
