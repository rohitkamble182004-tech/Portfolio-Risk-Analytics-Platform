import React from "react";
import { render, screen } from "@testing-library/react";
import { PortfolioListSection } from "../../components/dashboard/PortfolioListSection";

jest.mock("next/link", () => ({ __esModule: true, default: ({ children, href }: any) => <a href={href}>{children}</a> }));

describe("PortfolioListSection", () => {
  it("shows create-first-portfolio empty state for new user", () => {
    render(<PortfolioListSection portfolios={[]} isLoading={false} onDelete={jest.fn()} isSubmitting={false} />);
    expect(screen.getByText(/No portfolios yet/i)).toBeInTheDocument();
    expect(screen.getByText(/Create your first portfolio/i)).toBeInTheDocument();
  });

  it("shows loading skeletons", () => {
    const { container } = render(<PortfolioListSection portfolios={[]} isLoading={true} onDelete={jest.fn()} isSubmitting={false} />);
    expect(container.querySelectorAll(".skeleton").length).toBeGreaterThan(0);
  });
});
