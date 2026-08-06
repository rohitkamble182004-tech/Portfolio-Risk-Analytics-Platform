import React from "react";
import Link from "next/link";
import { PortfolioCard } from "./PortfolioCard";

export function PortfolioListSection({
  portfolios,
  isLoading,
  onDelete,
  isSubmitting,
}: {
  portfolios: any[];
  isLoading: boolean;
  onDelete: (id: string) => void;
  isSubmitting: boolean;
}) {
  return (
    <section className="port-section">
      <div className="port-section__header">
        <h2 className="port-section__title">Portfolios</h2>
        <span className="port-section__count">
          {Array.isArray(portfolios) ? portfolios.length : 0} total
        </span>
      </div>

      {isLoading ? (
        <div className="port-grid">
          {[0, 1, 2].map((i) => (
            <div key={i} className="port-card" style={{ gap: 10 }}>
              <div className="skeleton" style={{ height: 16, width: "60%" }} />
              <div className="skeleton" style={{ height: 48, marginTop: 8 }} />
              <div className="skeleton" style={{ height: 22, width: "40%" }} />
            </div>
          ))}
        </div>
      ) : !Array.isArray(portfolios) || portfolios.length === 0 ? (
        <div className="empty-state">
          <div className="empty-state__icon">📂</div>
          <h3>No portfolios yet</h3>
          <p>Create your first portfolio to start tracking risk and performance.</p>
          <Link href="/portfolio?new=true" className="btn btn-primary" style={{ marginTop: 12 }}>
            Create portfolio
          </Link>
        </div>
      ) : (
        <div className="port-grid">
          {portfolios.map((p, idx) => (
            <PortfolioCard
              key={p.id}
              p={p}
              idx={idx}
              onDelete={onDelete}
              isSubmitting={isSubmitting}
            />
          ))}
        </div>
      )}
    </section>
  );
}