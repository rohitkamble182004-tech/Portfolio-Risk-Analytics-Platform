/* ─── Safe formatter helpers ───────────────────────────────────────────── */
export const fmtCurrency = (value: number | null | undefined): string => {
  if (value == null || !Number.isFinite(value)) return "—";
  return new Intl.NumberFormat("en-US", {
    style: "currency",
    currency: "USD",
    notation: "compact",
    maximumFractionDigits: 2,
  }).format(value);
};

export const fmtPercent = (value: number | null | undefined): string => {
  if (value == null || !Number.isFinite(value)) return "—";
  return `${(value * 100).toFixed(2)}%`;
};