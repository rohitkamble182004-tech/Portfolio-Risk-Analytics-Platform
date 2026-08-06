import React from "react";
import { AddHoldingForm } from "../PortfolioForm";

export function AddHoldingPanel({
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
    <div className="card animate-in" style={{ marginBottom: 16 }}>
      <AddHoldingForm onSubmit={onSubmit} onCancel={onCancel} isSubmitting={isSubmitting} />
      {mutationError && (
        <div className="alert alert-error" style={{ marginTop: 12 }}>
          {mutationError}
        </div>
      )}
    </div>
  );
}