import React from "react";
import { CreatePortfolioForm } from "../PortfolioForm";

export function NewPortfolioPanel({
  onSubmit,
  onCancel,
  isSubmitting,
  mutationError,
}: {
  onSubmit: (payload: any) => Promise<void>;
  onCancel: () => void;
  isSubmitting: boolean;
  mutationError?: string | null;
}) {
  return (
    <div className="new-portfolio-container">
      <div className="page-header page-header--new-portfolio">
        <div>
          <h1 className="page-header__title">Create Portfolio</h1>
          <p className="page-header__sub">Define a new portfolio to track risk and performance.</p>
        </div>
      </div>
      <div className="card card--new-portfolio">
        <CreatePortfolioForm onSubmit={onSubmit} onCancel={onCancel} isSubmitting={isSubmitting} />
        {mutationError && (
          <div className="alert alert-error" style={{ marginTop: 12 }}>
            {mutationError}
          </div>
        )}
      </div>
    </div>
  );
}